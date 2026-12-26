using System.Collections.Generic;
using System.Threading;
using DOL.AI.Brain;
using DOL.GS.Keeps;
using DOL.GS.PacketHandler;
using DOL.Language;

namespace DOL.GS
{
    public class NpcCastingComponent : CastingComponent, ILosCheckListener
    {
        private GameNPC _npcOwner;
        private Dictionary<GameObject, List<SpellWaitingForLosCheck>> _spellsWaitingForLosCheck = new();
        private Lock _spellsWaitingForLosCheckLock = new();

        private bool IsCasterGuardOrImmobile => _npcOwner is GuardCaster || _npcOwner.MaxSpeedBase == 0;

        public NpcCastingComponent(GameNPC npcOwner) : base(npcOwner)
        {
            _npcOwner = npcOwner;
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

            SpellWaitingForLosCheck spellWaitingForLosCheck = new(spell, spellLine);

            lock (_spellsWaitingForLosCheckLock)
            {
                if (_spellsWaitingForLosCheck.TryGetValue(target, out var list))
                    list.Add(spellWaitingForLosCheck);
                else
                    _spellsWaitingForLosCheck[target] = [spellWaitingForLosCheck];
            }

            losChecker.Out.SendLosCheckRequest(_npcOwner, target, this);
            return true; // Consider the NPC is casting while waiting for the reply to prevent it from moving.
        }

        protected override GamePlayer GetLosChecker(GameLiving target)
        {
            if (target == Owner || target == null)
                return null;

            GamePlayer losChecker = target as GamePlayer;

            // GameBot's own BotBrain implements IControlledBrain so it can use
            // the ordinary pet/group command surface.  That does not make the
            // playerbot itself a pet.  Resolving its casts through the human
            // owner's client leaves autonomous and /spawn list casters waiting
            // on client LoS replies and lets repeated cast attempts consume
            // every AI turn.  Actual summoned pets still use their controlling
            // player's LoS proxy exactly as before.
            if (losChecker == null &&
                ShouldUseControlledOwnerLosProxy(_npcOwner is GameBot, _npcOwner.Brain is IControlledBrain) &&
                _npcOwner.Brain is IControlledBrain controlledBrain)
                losChecker = controlledBrain.GetPlayerOwner();

            if (losChecker == null && _npcOwner.Brain is StandardMobBrain)
            {
                List<GamePlayer> playersInRadius = _npcOwner.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE);

                if (playersInRadius.Count > 0)
                    losChecker = playersInRadius[Util.Random(playersInRadius.Count - 1)];
            }

            return losChecker;
        }

        public static bool ShouldUseControlledOwnerLosProxy(bool ownerIsGameBot, bool brainIsControlled) =>
            brainIsControlled && !ownerIsGameBot;

        public override void OnSpellCast(Spell spell)
        {
            if (!spell.IsHarmful || !spell.IsInstantCast)
                return;

            _npcOwner.ApplyInstantHarmfulSpellDelay();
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

            base.ClearSpellHandlers();
        }

        public override void OnOutOfRangeOrNoLos(GameObject target)
        {
            if (QueuedSpellHandler?.Target == target)
                ClearUpQueuedSpellHandler();

            // A bot's brain decides where it stands (stay, hold, kiting); don't send a caster into melee.
            if (_npcOwner is GameBot)
                return;

            // Immobile NPCs and caster guards forget about the target, other NPCs will try to move into range and line of sight.
            if (IsCasterGuardOrImmobile)
                (_npcOwner.Brain as StandardMobBrain)?.RemoveFromAggroList(target as GameLiving);
            else if (_npcOwner.TargetObject == target)
                _npcOwner.Follow(target, _npcOwner.StickMinimumRange, _npcOwner.StickMaximumRange);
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

                    return;
                }

                OnOutOfRangeOrNoLos(target);

                if (_npcOwner is NecromancerPet necromancerPet && necromancerPet.Owner is GamePlayer playerOwner)
                {
                    string message = LanguageMgr.GetTranslation(playerOwner.Client.Account.Language, "AI.Brain.Necromancer.PetCantSeeTarget", _npcOwner.Name);
                    NecromancerPetBrain.MessageToOwner(message, eChatType.CT_SpellResisted, playerOwner);
                }
            }
        }

        private readonly record struct SpellWaitingForLosCheck(Spell Spell, SpellLine SpellLine);
    }
}
