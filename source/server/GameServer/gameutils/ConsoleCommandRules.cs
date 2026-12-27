using System;
using System.Collections.Generic;

namespace DOL.GS
{
    /// <summary>
    /// Which commands the server console refuses before they run. Many handlers would do harm with its stand-in character
    /// instead of failing: a mob, keep or bind point saved at place 0,0,0 of region 0, an item or a finished quest saved for
    /// nobody, a group led by nobody. Whatever is not listed here and still needs a character is refused when it fails.
    /// </summary>
    public static class ConsoleCommandRules
    {
        /// <summary>Player commands are about the player's own character, so only these few run.</summary>
        public static readonly HashSet<string> PlayerCommandsThatWork = new(StringComparer.OrdinalIgnoreCase)
        {
            "&bottester", "&cmdhelp", "&lswhy", "&online", "&realm", "&realmtask", "&relics", "&serverinfo", "&servernews",
            "&version", "&viewreports", "&who",
        };

        /// <summary>Staff commands run, except these: they act on the character, its target or the place it stands.</summary>
        public static readonly HashSet<string> StaffCommandsThatNeedACharacter = new(StringComparer.OrdinalIgnoreCase)
        {
            // Save something at the character's place.
            "&addbind", "&addhookpoint", "&area", "&door", "&gmrelic", "&gmrelicpad", "&instance", "&jp", "&keep",
            "&keepcomponent", "&keepguard", "&merchant", "&minorelic", "&mob", "&npc", "&object", "&path", "&siegeweapon",
            "&spammob", "&xmob", "&zonepoint",
            // Change or save the character itself, its items or its quests.
            "&artifact", "&clearinventory", "&debug", "&epic", "&fly", "&genuniques", "&gmstealth", "&heal",
            "&lstest", "&mltrial", "&morph", "&mountgm", "&resetability", "&setsalvage", "&speclock", "&tempest",
            // Need a target or the place the character is in.
            "&blink", "&cast", "&freeze", "&GMinfo", "&harm", "&removehouse", "&speed", "&stop", "&taxitest",
            "&titlegm", "&walk", "&weather", "&zone",
        };

        public static bool NeedsCharacter(uint level, string[] args)
        {
            string command = args[0];
            string sub = args.Length > 1 ? args[1].ToLowerInvariant() : string.Empty;

            if (level <= (uint)ePrivLevel.Player)
                return !PlayerCommandsThatWork.Contains(command);

            return command.ToLowerInvariant() switch
            {
                // Without a target, the others change the character that types them.
                "&player" => sub is not ("save" or "kick" or "allchars"),
                "&reload" => sub is "mob" or "object",
                // These look up templates or load them again. The others work on an item of the character.
                "&item" => sub is not ("findid" or "findname" or "load" or "reloadall" or "loadpackage"),
                // Only the forms that move a named player to jail, to coordinates or to another named player.
                "&jump" => args.Length is not (4 or 6 or 7) || sub is "to" || args[2] is not "to" ||
                    args[3].Equals("me", StringComparison.OrdinalIgnoreCase),
                // "/plvl 1" with no name changes the account that types it.
                "&plvl" => args.Length == 2 && uint.TryParse(sub, out _),
                _ => StaffCommandsThatNeedACharacter.Contains(command),
            };
        }
    }
}
