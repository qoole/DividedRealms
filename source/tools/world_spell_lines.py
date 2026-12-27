"""The spell lines the server code asks for by name.

SkillBase.GetSpellLine returns nothing for a line the world lacks, and most callers don't expect that: the error sends a
player to the character screen or removes a monster or bot. So a release must not ship without one of these.
"""

NAMES = (
    # Monsters, guards, bots, procs, charges, potions, poisons, style effects, realm and class abilities.
    'Mob Spells', 'Item Effects', 'Potions', 'Mundane Poisons', 'Combat Style Effects', 'Reserved Spells', 'Realm Spells',
    'Character Abilities', 'Savagery',
    # Assassin bot poisons.
    'Infiltrator Envenom', 'Shadowblade Envenom', 'Nightshade Envenom',
    # The Necromancer's servant.
    'Necro Pet Insta Spells', 'Chants',
    # Master Level and Champion paths.
    'Banelord', 'Battlemaster', 'Convoker', 'Perfecter', 'Sojourner', 'Spymaster', 'Stormlord', 'Warlord',
    'ChampionAlbion', 'ChampionMidgard', 'ChampionHibernia',
)

# Asked for only by a spell that nothing grants (MonsterRez, spell 70061).
UNUSED = ('Summon Monster',)


def missing(con) -> list:
    """The names without a SpellLine row. The server compares them exactly, upper and lower case included."""
    present = {name for name, in con.execute('SELECT KeyName FROM SpellLine')}
    return [name for name in NAMES if name not in present]
