using System;
using System.Collections.Generic;
using System.Threading;
using DOL.AI.Brain;
using DOL.GS.Keeps;
using DOL.GS.PacketHandler;
using DOL.GS.Spells;
using DOL.Language;

namespace DOL.GS
{
    public class NpcCastingComponent : CastingComponent, ILosCheckListener
    {
        private const int LOS_ANSWER_MARGIN = 1000;

        private readonly GameNPC _npcOwner;
        private readonly Dictionary<GameObject, List<SpellWaitingForLosCheck>> _spellsWaitingForLosCheck = new();
        private readonly Lock _spellsWaitingForLosCheckLock = new();
        private readonly QueuedCastLosCheckListener _queuedCastLosCheckListener;

        public override SpellHandler QueuedSpellHandler
        {
            get => base.QueuedSpellHandler;
            protected set
            {
                if (value != null && base.QueuedSpellHandler != null && base.QueuedSpellHandler != value)
                    (_npcOwner.Brain as NecromancerPetBrain)?.ReturnOrder(base.QueuedSpellHandler.Spell, NecromancerPetBrain.REPLACED);

                base.QueuedSpellHandler = value;

                if (base.QueuedSpellHandler != null)
                    StartQueuedCastLosCheck();
                else
                    _queuedCastLosCheckListener.StopAndClear();
            }
        }

        public GameLiving LastNegativeLosCheckTarget { get; private set; }
        private bool IsCasterGuardOrImmobile => _npcOwner is GuardCaster || _npcOwner.MaxSpeedBase == 0;

        public NpcCastingComponent(GameNPC npcOwner) : base(npcOwner)
        {
            _npcOwner = npcOwner;
            _queuedCastLosCheckListener = new(this);
        }

        /// <summary>
        /// True while at least one NPC spell is waiting for a client-assisted
        /// LoS answer. This state lives outside CastingComponent's ordinary
        /// start-skill queue, so support brains must be able to observe it to
        /// avoid submitting the same spell again every Think tick.
        /// </summary>
        public bool HasPendingLosCheckRequests
        {
            get
            {
                lock (_spellsWaitingForLosCheckLock)
                {
                    foreach (List<SpellWaitingForLosCheck> pending in _spellsWaitingForLosCheck.Values)
                        if (pending.Count != 0)
                            return true;

                    return false;
                }
            }
        }

        protected override bool RequestCastSpellInternal(
            Spell spell,
            SpellLine spellLine,
            ISpellCastingAbilityHandler spellCastingAbilityHandler,
            GameLiving target,
            GamePlayer losChecker)
        {
            if (losChecker == null)
                return base.RequestCastSpellInternal(spell, spellLine, spellCastingAbilityHandler, target, null);

            SpellWaitingForLosCheck spellWaitingForLosCheck = new(spell, spellLine, GameLoop.GameLoopTime);

            lock (_spellsWaitingForLosCheckLock)
            {
                if (_spellsWaitingForLosCheck.TryGetValue(target, out var list))
                    list.Add(spellWaitingForLosCheck);
                else
                    _spellsWaitingForLosCheck[target] = [spellWaitingForLosCheck];
            }

            losChecker.Out.SendLosCheckRequest(_npcOwner, target, this);

            // Consider the NPC is casting until we know it doesn't have LoS against this target.
            // This prevents it from moving while waiting for a LoS check.
            return LastNegativeLosCheckTarget != target;
        }

        /// <summary>
        /// Also true while the spell waits for its line of sight answer. No answer ever comes when the question could not be
        /// sent or when the target has left the world; the spell is then dropped here, after the time an answer can take.
        /// </summary>
        public override bool IsHandling(Spell spell)
        {
            // Spells go from here to the casting requests, so look here first.
            lock (_spellsWaitingForLosCheckLock)
            {
                foreach ((GameObject target, List<SpellWaitingForLosCheck> list) in _spellsWaitingForLosCheck)
                {
                    int index = list.FindIndex(waiting => ReferenceEquals(waiting.Spell, spell));

                    if (index < 0)
                        continue;

                    if (GameLoop.GameLoopTime - list[index].AskedAt <= Math.Max(0, ServerProperties.Properties.LOS_CHECK_TIMEOUT) + LOS_ANSWER_MARGIN)
                        return true;

                    list.RemoveAt(index);

                    if (list.Count == 0)
                        _spellsWaitingForLosCheck.Remove(target);

                    return false;
                }
            }

            return base.IsHandling(spell);
        }

        protected override GamePlayer GetLosChecker(GameLiving target)
        {
            return _npcOwner.Brain.GetLosChecker(target);
        }

        public override void ClearSpellHandlers()
        {
            // Make sure NPCs don't start casting pending spells after being told to stop.
            lock (_spellsWaitingForLosCheckLock)
            {
                _spellsWaitingForLosCheck.Clear();
            }

            // Don't clear the attack spell queue here.
            if (_npcOwner.Brain is NecromancerPetBrain necromancerPetBrain)
                necromancerPetBrain.ClearSpellQueue();

            LastNegativeLosCheckTarget = null;
            base.ClearSpellHandlers();
        }

        public override void OnOutOfRangeOrNoLos(GameObject target)
        {
            if (QueuedSpellHandler?.Target == target)
                ClearQueuedSpellHandler();

            // A bot's brain decides where it stands (stay, hold, kiting); don't send a caster into melee.
            if (_npcOwner is GameBot)
                return;

            // Immobile NPCs and caster guards forget about the target.
            if (IsCasterGuardOrImmobile)
            {
                // Keep the target in the aggro list while the NPC is still casting on that target.
                // This ensures that the brain doesn't interfere with spell casting by entering an idle state prematurely.
                if (!_npcOwner.IsCasting || SpellHandler.Target != target)
                    (_npcOwner.Brain as StandardMobBrain)?.RemoveFromAggroList(target as GameLiving);

                return;
            }

            if (_npcOwner.TargetObject == target)
                LastNegativeLosCheckTarget = target as GameLiving;
        }

        public override void OnSpellCast(Spell spell)
        {
            if (!spell.IsHarmful || !spell.IsInstantCast)
                return;

            _npcOwner.ApplyInstantHarmfulSpellDelay();
        }

        public override void PromoteQueuedSpellHandler()
        {
            if (_npcOwner.Brain is StandardMobBrain brain)
            {
                if (brain is NecromancerPetBrain necroBrain)
                    necroBrain.CheckAttackSpellQueue();

                if (QueuedSpellHandler != null)
                {
                   if (!brain.CanSpellStillBeCastOnTarget(QueuedSpellHandler.Spell, QueuedSpellHandler.Target))
                        QueuedSpellHandler = null;
                }
            }

            base.PromoteQueuedSpellHandler();
        }

        protected override void Stop()
        {
            base.Stop();
            _queuedCastLosCheckListener.StopAndClear();
            LastNegativeLosCheckTarget = null;
        }

        public void HandleLosCheckResponse(GamePlayer losChecker, LosCheckResponse response, ushort targetId)
        {
            GameObject target = _npcOwner.CurrentRegion.GetObject(targetId);

            if (target == null)
                return;

            lock (_spellsWaitingForLosCheckLock)
            {
                if (!_spellsWaitingForLosCheck.Remove(target, out var list))
                    return;

                if (response is LosCheckResponse.True)
                {
                    foreach (SpellWaitingForLosCheck spellWaitingForLosCheck in list)
                    {
                        Spell spell = spellWaitingForLosCheck.Spell;
                        SpellLine spellLine = spellWaitingForLosCheck.SpellLine;

                        if (spellLine != null && spell != null)
                            base.RequestCastSpellInternal(spell, spellLine, null, target as GameLiving, losChecker);
                    }
                }
                else
                {
                    OnOutOfRangeOrNoLos(target);

                    bool wasOrder = false;

                    if (_npcOwner.Brain is NecromancerPetBrain necromancerPetBrain)
                    {
                        foreach (SpellWaitingForLosCheck spellWaitingForLosCheck in list)
                            wasOrder |= necromancerPetBrain.ReturnOrder(spellWaitingForLosCheck.Spell, "it can't see its target");
                    }

                    if (!wasOrder && _npcOwner is NecromancerPet necromancerPet && necromancerPet.Owner is GamePlayer playerOwner)
                    {
                        string message = LanguageMgr.GetTranslation(playerOwner.Client.Account.Language, "AI.Brain.Necromancer.PetCantSeeTarget", _npcOwner.Name);
                        NecromancerPetBrain.MessageToOwner(message, eChatType.CT_SpellResisted, playerOwner);
                    }
                }
            }
        }

        private void StartQueuedCastLosCheck()
        {
            if (_queuedCastLosCheckListener.IsAlive)
            {
                if (_queuedCastLosCheckListener.QueuedSpellHandler == QueuedSpellHandler)
                    return;

                _queuedCastLosCheckListener.StopAndClear();
            }

            if (QueuedSpellHandler.LosChecker == null)
            {
                QueuedSpellHandler.HasLos = true;
                return;
            }

            GameLiving target = QueuedSpellHandler.Target;

            if (target == null || target == Owner)
            {
                QueuedSpellHandler.HasLos = true;
                return;
            }

            _queuedCastLosCheckListener.QueuedSpellHandler = QueuedSpellHandler;
            _queuedCastLosCheckListener.Start();
        }

        private class QueuedCastLosCheckListener : ECSGameTimerWrapperBase, ILosCheckListener
        {
            public SpellHandler QueuedSpellHandler { get; set; }

            public QueuedCastLosCheckListener(CastingComponent castingComponent) : base(castingComponent.Owner)
            {
                Interval = ServerProperties.Properties.CHECK_LOS_DURING_CAST_MINIMUM_INTERVAL;
            }

            public void HandleLosCheckResponse(GamePlayer player, LosCheckResponse response, ushort targetId)
            {
                if (QueuedSpellHandler == null)
                    return;

                QueuedSpellHandler.HasLos = response is LosCheckResponse.True;
            }

            public void StopAndClear()
            {
                Stop();
                QueuedSpellHandler = null;
            }

            protected override int OnTick(ECSGameTimer timer)
            {
                if (QueuedSpellHandler == null)
                    return 0;

                // The player asked can leave the game while the spell is queued.
                if (QueuedSpellHandler.LosChecker?.Out == null || QueuedSpellHandler.Target == null)
                {
                    QueuedSpellHandler.HasLos = true;
                    return 0;
                }

                QueuedSpellHandler.LosChecker.Out.SendLosCheckRequest(Owner, QueuedSpellHandler.Target, this);
                return Interval;
            }
        }

        private readonly record struct SpellWaitingForLosCheck(Spell Spell, SpellLine SpellLine, long AskedAt);
    }
}
