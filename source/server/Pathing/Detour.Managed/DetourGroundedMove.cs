using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpenDAoC.Pathing
{
    // Divided Realms: the one native call that only our copy of DetourInterface.cpp exports. It has a file of its own so
    // that the rest of this project stays identical to OpenDAoC-Core's.
    public static partial class DetourNative
    {
        [LibraryImport(LIBRARY_NAME)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        public static partial EDtStatus MoveAlongSurfaceGrounded(
            IntPtr query,
            ReadOnlySpan<float> start,
            ReadOnlySpan<float> end,
            ReadOnlySpan<float> polyPickExt,
            ReadOnlySpan<EDtPolyFlags> filter,
            Span<float> outputVector);
    }

    public static class DetourGroundedMove
    {
        /// <summary>MoveAlongSurface, with the height of the mesh at the end point.</summary>
        public static Vector3? MoveAlongSurfaceGrounded(this DetourNavMeshQuery query, Vector3 start, Vector3 end,
            Vector3 halfExtents, ReadOnlySpan<EDtPolyFlags> filters)
        {
            Span<float> startFloats = stackalloc float[3];
            Span<float> endFloats = stackalloc float[3];
            Span<float> extents = stackalloc float[3];
            Span<float> result = stackalloc float[3];
            RecastCoords.FillRecastFloats(start, startFloats);
            RecastCoords.FillRecastFloats(end, endFloats);
            RecastCoords.FillRecastFloats(halfExtents, extents);

            EDtStatus status = DetourNative.MoveAlongSurfaceGrounded(query.Handle, startFloats, endFloats, extents, filters, result);
            return status.Succeeded() ? RecastCoords.FromRecastFloats(result) : null;
        }
    }
}
