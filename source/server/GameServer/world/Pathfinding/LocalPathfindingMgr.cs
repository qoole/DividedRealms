using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DOL.Logging;
using OpenDAoC.Pathing;

namespace DOL.GS
{
    public sealed class LocalPathfindingMgr : PathfindingMgrBase
    {
        // One of Core's queries, counted, and freed even if its lease is lost.
        private sealed class PooledQuery : IDisposable
        {
            private DetourNavMeshQuery _query;

            public PooledQuery(DetourNavMesh mesh)
            {
                _query = mesh.CreateQuery();
                Interlocked.Increment(ref _queriesCreated);
                Interlocked.Increment(ref _queriesLive);
            }

            public DetourNavMeshQuery Detour => _query;

            public void Dispose()
            {
                Free();
                GC.SuppressFinalize(this);
            }

            ~PooledQuery() => Free();

            private void Free()
            {
                DetourNavMeshQuery query = Interlocked.Exchange(ref _query, null);
                if (query == null) return;
                query.Dispose();
                Interlocked.Decrement(ref _queriesLive);
            }
        }

        private static readonly Logger log = LoggerManager.Create(MethodBase.GetCurrentMethod().DeclaringType);

        private static readonly Dictionary<ushort, DetourNavMesh> _navMeshes = new();
        private static readonly Lock _navMeshesLock = new();

        private static readonly Dictionary<GameDoorBase, ulong[]> _doorPolyRefs = new();
        private static readonly Lock _doorPolyRefsLock = new();

        // Native Detour queries (about 0.7 MB each, MAX_NODES 16,384), pooled per zone and lent for one call.
        // Owner, 2026-10-20: they were kept per thread and zone and never freed. Every .NET pool thread that ran a
        // town-route check built its own set, which leaked when the thread retired, and every game-loop worker kept
        // one for each zone it ever touched: native memory grew about 250 MB an hour in every 600-per-realm run.
        private sealed class ZoneQueries
        {
            private readonly System.Collections.Concurrent.ConcurrentBag<PooledQuery> _idle = new();
            private int _idleCount;
            private volatile bool _retired;

            public PooledQuery Rent(DetourNavMesh mesh)
            {
                if (_idle.TryTake(out PooledQuery query))
                {
                    Interlocked.Decrement(ref _idleCount);
                    return query;
                }
                return new(mesh);
            }

            public void Return(PooledQuery query)
            {
                if (_retired)
                {
                    query.Dispose();
                    return;
                }
                if (Interlocked.Increment(ref _idleCount) > MaxIdleQueriesPerZone)
                {
                    // More threads than usual met in this zone at once: keep the usual number, free the rest.
                    Interlocked.Decrement(ref _idleCount);
                    query.Dispose();
                    return;
                }
                _idle.Add(query);
                if (_retired) Drain();
            }

            /// <summary>The zone's navmesh is gone: free every idle query, and each lent one when it comes back.</summary>
            public void Retire()
            {
                _retired = true;
                Drain();
            }

            private void Drain()
            {
                while (_idle.TryTake(out PooledQuery query))
                {
                    Interlocked.Decrement(ref _idleCount);
                    query.Dispose();
                }
            }
        }

        /// <summary>One query lent for one call; disposing it hands the query back to its zone's pool.</summary>
        private readonly ref struct QueryLease
        {
            private readonly ZoneQueries _pool;
            private readonly PooledQuery _query;

            public DetourNavMeshQuery Query => _query?.Detour;

            public QueryLease(ZoneQueries pool, PooledQuery query)
            {
                _pool = pool;
                _query = query;
            }

            public void Dispose()
            {
                if (_query != null) _pool.Return(_query);
            }
        }

        private static readonly int MaxIdleQueriesPerZone = Math.Max(4, Environment.ProcessorCount);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<ushort, ZoneQueries> _queryPools = new();
        private static long _queriesCreated;
        private static long _queriesLive;

        /// <summary>Native Detour queries alive now (SERVER_MEMORY).</summary>
        public static long LiveQueries => Interlocked.Read(ref _queriesLive);
        /// <summary>Native Detour queries made since start (SERVER_MEMORY).</summary>
        public static long QueriesCreated => Interlocked.Read(ref _queriesCreated);

        private static readonly Vector3 _defaultHalfExtents = RecastCoords.DefaultHalfExtents;
        private static readonly EDtPolyFlags[] _doorMask = [EDtPolyFlags.Door, 0];

        public override bool Init()
        {
            if (!DetourNavMesh.TryProbeNativeLibrary(out Exception error))
            {
                if (log.IsErrorEnabled)
                    log.Error($"{nameof(LocalPathfindingMgr)} did not find the Detour library", error);

                return false;
            }

            Parallel.ForEach(WorldMgr.Zones.Values, LoadNavMesh);
            return true;
        }

        public static void LoadNavMesh(Zone zone)
        {
            ushort id = zone.ID;
            string path = Path.GetFullPath(Path.Join("navmesh", $"zone{id:D3}.nav"));

            if (!File.Exists(path))
            {
                // Fall back to old "pathing" folder for backwards compatibility.
                path = Path.GetFullPath(Path.Join("pathing", $"zone{id:D3}.nav"));

                if (!File.Exists(path))
                {
                    if (log.IsDebugEnabled)
                        log.Debug($"Loading NavMesh failed for zone {id}! (File not found: {path})");

                    return;
                }
            }

            // DR-376: the native loader never checks its reads or addTile, so a short or damaged file loads as tiles
            // of zeros that crash Detour only when a path reaches them. Refuse such a file here.
            string invalid = NavMeshFileCheck.Problem(path);
            if (invalid != null)
            {
                if (log.IsErrorEnabled)
                    log.Error($"Loading NavMesh refused for zone {id}: {path} is damaged ({invalid}). The zone runs without a navmesh.");

                return;
            }

            DetourNavMesh mesh = DetourNavMesh.TryLoad(path);

            if (mesh == null)
            {
                if (log.IsErrorEnabled)
                    log.Error($"Loading NavMesh failed for zone {id}!");

                return;
            }

            if (log.IsInfoEnabled)
                log.Info($"Loading NavMesh successful for zone {id}");

            lock (_navMeshesLock)
            {
                _navMeshes[zone.ID] = mesh;
            }

            zone.IsPathfindingEnabled = true;
            NavigationGeometryRevision.Changed(zone);
        }

        public static void UnloadNavMesh(Zone zone)
        {
            if (!_navMeshes.TryGetValue(zone.ID, out DetourNavMesh mesh))
                return;

            zone.IsPathfindingEnabled = false;
            NavigationGeometryRevision.Changed(zone);
            if (_queryPools.TryRemove(zone.ID, out ZoneQueries queries))
                queries.Retire();
            mesh.Dispose();
            _navMeshes.Remove(zone.ID);
        }

        public override void Stop()
        {
            foreach (ushort zoneId in _queryPools.Keys)
                if (_queryPools.TryRemove(zoneId, out ZoneQueries queries))
                    queries.Retire();

            foreach (DetourNavMesh mesh in _navMeshes.Values)
                mesh.Dispose();

            _navMeshes.Clear();
        }

        public override bool RegisterDoor(GameDoorBase door)
        {
            const int MAX_DOOR_POLYS = 12;

            Zone zone = door.CurrentZone;

            if (zone == null)
                return false;

            ulong[] polyRefs = GetNearestPolys(zone, new(door.X, door.Y, door.Z), _doorMask, MAX_DOOR_POLYS);

            if (polyRefs.Length == 0)
                return false;

            lock (_doorPolyRefsLock)
            {
                _doorPolyRefs.Add(door, polyRefs);
            }

            UpdateDoorFlags(zone, door);
            return true;
        }

        public override bool UpdateDoorFlags(GameDoorBase door)
        {
            Zone zone = door.CurrentZone;

            return zone != null && UpdateDoorFlags(zone, door);
        }

        private static bool UpdateDoorFlags(Zone zone, GameDoorBase door)
        {
            ulong[] polyRef;

            lock (_doorPolyRefsLock)
            {
                if (!_doorPolyRefs.TryGetValue(door, out polyRef))
                    return false;
            }

            bool updated = TryGetMesh(zone, out DetourNavMesh mesh) && UpdateDoorFlags(mesh, polyRef, door);
            if (updated) NavigationGeometryRevision.Changed(zone);
            return updated;
        }

        private static bool UpdateDoorFlags(DetourNavMesh mesh, ulong[] polyRefs, GameDoorBase door)
        {
            bool isBlockingDoor = door.State is eDoorState.Closed && !door.CanBeOpenedViaInteraction;
            EDtPolyFlags flagsToRemove = isBlockingDoor ? EDtPolyFlags.Door : EDtPolyFlags.BlockingDoor;
            EDtPolyFlags flagsToAdd = isBlockingDoor ? EDtPolyFlags.BlockingDoor : EDtPolyFlags.Door;
            return mesh.UpdateFlags(polyRefs, flagsToRemove, flagsToAdd).Succeeded();
        }

        private static bool TryGetMesh(Zone zone, out DetourNavMesh mesh)
        {
            mesh = null;
            if (zone == null) return false;
            return _navMeshes.TryGetValue(zone.ID, out mesh);
        }

        private static QueryLease RentQuery(Zone zone)
        {
            if (!TryGetMesh(zone, out DetourNavMesh mesh))
                return default;
            ZoneQueries pool = _queryPools.GetOrAdd(zone.ID, static _ => new());
            return new(pool, pool.Rent(mesh));
        }

        public override PathfindingResult GetPathStraight(Zone zone, Vector3 start, Vector3 end, EDtPolyFlags[] filters, Span<WrappedPathfindingNode> destination)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return new(PathfindingStatus.NoPathFound, 0);

            Vector3[] rentedPositions = ArrayPool<Vector3>.Shared.Rent(DetourNavMeshQuery.MAX_POLY);
            EDtPolyFlags[] rentedFlags = ArrayPool<EDtPolyFlags>.Shared.Rent(DetourNavMeshQuery.MAX_POLY);

            try
            {
                Span<Vector3> positions = rentedPositions.AsSpan(0, DetourNavMeshQuery.MAX_POLY);
                Span<EDtPolyFlags> flags = rentedFlags.AsSpan(0, DetourNavMeshQuery.MAX_POLY);

                long profiled = NavQueryProfile.Start();
                PathQueryResult result = query.PathStraight(start, end, _defaultHalfExtents, filters,
                    EDtStraightPathOptions.DT_STRAIGHTPATH_ALL_CROSSINGS, positions, flags);
                NavQueryProfile.Stop(NavQueryProfile.Kind.PathStraight, profiled);

                if (!result.Success)
                    return new(PathfindingStatus.NoPathFound, 0);

                int numNodes = result.PointCount;

                if (destination.Length < numNodes)
                    return new(PathfindingStatus.BufferTooSmall, numNodes);

                // ALL_CROSSINGS emits one node per polygon edge crossed. Where several
                // polygons share a vertex (a four-tile corner on the Iarnwood slope has
                // five) those crossings coincide, giving the same point two or three
                // times. A zero-length step has no direction, so line-of-sight checks
                // toward it fail and actors stalled on the corner. Merge them.
                for (int i = 0; i < numNodes; i++)
                    destination[i] = new(positions[i], flags[i]);
                int kept = MergeCoincidentNodes(destination, numNodes);

                PathfindingStatus pathfindingStatus = result.Partial ? PathfindingStatus.PartialPathFound : PathfindingStatus.PathFound;
                return new(pathfindingStatus, kept);
            }
            finally
            {
                ArrayPool<Vector3>.Shared.Return(rentedPositions);
                ArrayPool<EDtPolyFlags>.Shared.Return(rentedFlags);
            }
        }

        public Vector3? GetMoveAlongSurfaceGrounded(Zone zone, Vector3 start, Vector3 end, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            return query?.MoveAlongSurfaceGrounded(start, end, _defaultHalfExtents, filters);
        }

        public override Vector3? GetMoveAlongSurface(Zone zone, Vector3 start, Vector3 end, EDtPolyFlags[] filters)
        {
            // Confusing name, see Detour docs for what it does.
            // Should not be used for pathfinding, only for small adjustments to positions.

            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return null;

            long profiled = NavQueryProfile.Start();
            Vector3? result = query.MoveAlongSurface(start, end, _defaultHalfExtents, filters);
            NavQueryProfile.Stop(NavQueryProfile.Kind.OtherQuery, profiled);
            return result;
        }

        public override Vector3? GetRandomPoint(Zone zone, Vector3 position, float radius, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return null;

            long profiled = NavQueryProfile.Start();
            Vector3? result = query.FindRandomPointAroundCircle(position, radius, _defaultHalfExtents, filters);
            NavQueryProfile.Stop(NavQueryProfile.Kind.OtherQuery, profiled);
            return result;
        }

        public override Vector3? GetClosestPoint(Zone zone, Vector3 position, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return null;

            long profiled = NavQueryProfile.Start();
            Vector3? result = query.FindClosestPoint(position, _defaultHalfExtents, filters);
            NavQueryProfile.Stop(NavQueryProfile.Kind.ClosestPoint, profiled);
            return result;
        }

        public override Vector3? GetClosestPoint(Zone zone, Vector3 position, float xRange, float yRange, float zRange, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return null;

            long profiled = NavQueryProfile.Start();
            Vector3? result = query.FindClosestPoint(position, new(xRange, yRange, zRange), filters);
            NavQueryProfile.Stop(NavQueryProfile.Kind.ClosestPoint, profiled);
            return result;
        }

        public override Vector3? GetClosestPointInBounds(Zone zone, Vector3 origin, Vector3 minOffset, Vector3 maxOffset, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            return lease.Query?.FindClosestPointInBounds(origin, minOffset, maxOffset, filters);
        }

        public override Vector3? GetRoofAbove(Zone zone, Vector3 position, float maxHeight, EDtPolyFlags[] filters)
        {
            const float RADIUS = 3f;

            return GetClosestPointInBounds(
                zone, position,
                new(-RADIUS, -RADIUS, 20f), // Slightly above current position to avoid getting the current floor.
                new(RADIUS, RADIUS, maxHeight),
                filters
            );
        }

        public override Vector3? GetFloorBeneath(Zone zone, Vector3 position, float maxDepth, EDtPolyFlags[] filters)
        {
            const float RADIUS = 3f;

            return GetClosestPointInBounds(
                zone, position,
                new(-RADIUS, -RADIUS, -maxDepth),
                new(RADIUS, RADIUS, 20f), // Slightly above current position to allow getting the current floor.
                filters
            );
        }

        public override bool TrySnapToMesh(Zone zone, ref Vector3 position, float range)
        {
            Vector3? closestPoint = PathfindingProvider.Instance.GetClosestPoint(
                zone,
                position,
                range,
                range,
                range,
                PathfindingProvider.Instance.DefaultFilters);

            if (!closestPoint.HasValue)
                return false;

            position = closestPoint.Value;
            return true;
        }

        public override bool HasLineOfSight(Zone zone, Vector3 position, Vector3 target, EDtPolyFlags[] filters)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return false;

            if (query.HasLineOfSight(position, target, _defaultHalfExtents, filters))
                return true;

            // A ray starting exactly on a vertex shared by several polygons can start
            // in a neighbour whose edge is a wall, and report no sight to a point that
            // is plainly visible (seen at the Iarnwood four-tile corner). Retry once from
            // 2 units along the same ray; the ray itself is unchanged.
            Vector3 direction = target - position;
            if (direction.LengthSquared() <= VERTEX_RETRY_MIN_DISTANCE * VERTEX_RETRY_MIN_DISTANCE)
                return false;
            Vector3 offset = Vector3.Normalize(direction) * VERTEX_RETRY_OFFSET;
            return query.HasLineOfSight(position + offset, target, _defaultHalfExtents, filters);
        }

        public const float DUPLICATE_NODE_DISTANCE = 1f;

        /// <summary>
        /// Merges consecutive nodes less than 1 unit apart into the first (flags combined, so a
        /// door crossing is kept). The final node is always kept. Returns the new count.
        /// </summary>
        public static int MergeCoincidentNodes(Span<WrappedPathfindingNode> nodes, int count)
        {
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                WrappedPathfindingNode node = nodes[i];
                if (kept > 0 && i < count - 1 &&
                    Vector3.DistanceSquared(nodes[kept - 1].Position, node.Position) < DUPLICATE_NODE_DISTANCE * DUPLICATE_NODE_DISTANCE)
                {
                    nodes[kept - 1] = new(nodes[kept - 1].Position, nodes[kept - 1].Flags | node.Flags);
                    continue;
                }
                nodes[kept++] = node;
            }
            return kept;
        }
        public const float VERTEX_RETRY_OFFSET = 2f;
        public const float VERTEX_RETRY_MIN_DISTANCE = 4f;

        private static ulong[] GetNearestPolys(Zone zone, Vector3 point, EDtPolyFlags[] filters, int maxPolyCount)
        {
            using QueryLease lease = RentQuery(zone);
            DetourNavMeshQuery query = lease.Query;
            if (query == null)
                return [];

            Span<ulong> polyRefs = stackalloc ulong[maxPolyCount];
            int count = query.GetPolysInBox(point, new(64f, 64f, 128f), filters, polyRefs);

            if (count == maxPolyCount && log.IsWarnEnabled)
                log.Warn($"{nameof(GetNearestPolys)} found {maxPolyCount} or more polygons near point {point} in zone {zone.ID}");

            return count == 0 ? [] : polyRefs[..count].ToArray();
        }

        public override bool HasNavmesh(Zone zone)
        {
            return zone != null && _navMeshes.ContainsKey(zone.ID);
        }

        public override bool IsAvailable => true;
    }
}
