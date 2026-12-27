"""Tests of world_spell_lines.py: the list matches the server code, and a missing line is found."""
import re
import sqlite3
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import world_spell_lines as lines  # noqa: E402

GAME_SERVER = Path(__file__).resolve().parents[2] / 'server/GameServer'


def names_in_code() -> set:
    constants = dict(re.findall(r'public const string (\w+) = "([^"]+)"', (GAME_SERVER / 'GlobalConstants.cs').read_text('utf-8-sig')))
    found = set()
    for path in GAME_SERVER.rglob('*.cs'):
        text = path.read_text('utf-8-sig', errors='replace')
        if 'GetSpellLine(' not in text:
            continue
        code = '\n'.join(line for line in re.sub(r'/\*.*?\*/', '', text, flags=re.S).split('\n') if not line.lstrip().startswith('//'))
        found.update(re.findall(r'SkillBase\.GetSpellLine\("([^"]+)"\)', code))
        found.update(constants[name] for name in re.findall(r'SkillBase\.GetSpellLine\(GlobalSpellsLines\.(\w+)', code))
    return found


def world(names) -> sqlite3.Connection:
    con = sqlite3.connect(':memory:')
    con.execute('CREATE TABLE SpellLine (KeyName TEXT)')
    con.executemany('INSERT INTO SpellLine VALUES (?)', [(name,) for name in names])
    return con


class WorldSpellLineTests(unittest.TestCase):
    def test_every_name_in_the_code_is_listed(self):
        found = names_in_code()
        self.assertIn('Mob Spells', found)
        self.assertIn('Chants', found)
        self.assertEqual(found - set(lines.NAMES) - set(lines.UNUSED), set())

    def test_a_complete_world_passes(self):
        self.assertEqual(lines.missing(world(lines.NAMES)), [])

    def test_a_missing_or_misspelled_line_is_found(self):
        names = [name for name in lines.NAMES if name not in ('Potions', 'Chants')] + ['chants']
        self.assertEqual(lines.missing(world(names)), ['Potions', 'Chants'])


if __name__ == '__main__':
    unittest.main()
