using DOL.AI;

namespace DOL.GS
{
    /// <summary>
    /// Names an item of a tick for the log from another thread. Reads plain fields only: the item's own thread may be
    /// stuck holding any lock.
    /// </summary>
    public static class TickItemDescription
    {
        public static string Of(object item)
        {
            return item switch
            {
                null => "nothing",
                GameObject gameObject => Of(gameObject),
                GameClient client => client.Player == null ? "a client without a character" : Of(client.Player),
                ABrain brain => $"{brain.GetType().Name} of {Of(brain.Body)}",
                ECSGameTimer timer => $"timer {timer.CallbackInfo?.DeclaringType?.Name}.{timer.CallbackInfo?.Name} of {Of(timer.Owner)}",
                ECSGameEffect effect => $"effect {effect.EffectType} on {Of(effect.Owner)}",
                AttackComponent component => $"attack of {Of(component.owner)}",
                CastingComponent component => $"casting of {Of(component.Owner)}",
                CraftComponent component => $"crafting of {Of(component.Owner)}",
                EffectListComponent component => $"effects of {Of(component.Owner)}",
                MovementComponent component => $"movement of {Of(component.Owner)}",
                LivingBeingKilled death => $"death of {Of(death.Killed)}",
                SubZoneObject zoneObject => $"zone change of {Of(zoneObject.Node?.Value)}",
                _ => item.GetType().Name
            };
        }

        private static string Of(GameObject gameObject)
        {
            if (gameObject == null)
                return "nobody";

            string kind = gameObject switch
            {
                GamePlayer => "player",
                GameBot { IsAutonomousWorldBot: true } => "gamebot",
                GameBot => "companion bot",
                _ => gameObject.GetType().Name
            };

            return $"{kind} \"{gameObject.Name}\" (id {gameObject.ObjectID}, region {gameObject.CurrentRegionID})";
        }
    }
}
