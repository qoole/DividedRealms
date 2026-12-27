"""Tests of world_class_names.py: classes are read from the server code, and a name without a class is found."""
import sqlite3
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import world_class_names as names  # noqa: E402


def world(*mobs) -> sqlite3.Connection:
    con = sqlite3.connect(':memory:')
    con.execute('CREATE TABLE Mob (ClassType TEXT, Brain TEXT)')
    con.executemany('INSERT INTO Mob VALUES (?, ?)', mobs)
    return con


class WorldClassNameTests(unittest.TestCase):
    def test_a_class_belongs_to_the_namespace_above_it(self):
        text = 'namespace DOL.GS\n{\n\tpublic class A : GameNPC {}\n}\nnamespace DOL.AI.Brain\n{\n    public sealed class B {}\n}\n'
        self.assertEqual(names.classes_in(text), {'DOL.GS.A', 'DOL.AI.Brain.B'})

    def test_a_namespace_can_be_inside_another(self):
        text = 'namespace DOL.GS.Scripts\n{\n// }\nclass A { string s = "}"; }\nnamespace DOL.AI.Brain\n{\nclass B {}\n}\nclass C {}\n}\n'
        self.assertEqual(names.classes_in(text), {'DOL.GS.Scripts.A', 'DOL.GS.Scripts.DOL.AI.Brain.B', 'DOL.GS.Scripts.C'})

    def test_a_name_without_a_class_is_found(self):
        con = world(('DOL.GS.A', ''), ('DOL.GS.Gone', None), ('DOL.GS.Gone', 'DOL.AI.Brain.NightSpawnBrain'))
        self.assertEqual(names.missing(con, {'DOL.GS.A'}), ['Mob.ClassType DOL.GS.Gone (2)'])

    def test_the_server_has_the_farm_controllers_of_our_world(self):
        found = names.classes_in_code()
        self.assertLessEqual({f'DOL.GS.ParthananFarmController{n}' for n in '123'}, found)
        self.assertEqual({name for name in names.HARMLESS if name in found}, set())


if __name__ == '__main__':
    unittest.main()
