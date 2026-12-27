"""The server classes the world data asks for by name.

A monster whose class is gone becomes a plain GameNPC: it stands there without its script, and only one line in the
server log says so. OpenDAoC-Core renames such classes and changes its own world to match, which ours does not follow.
Run this after a merge; the package builder runs it too:

    python source/tools/world_class_names.py <world .db>
"""
from __future__ import annotations

import re
import sqlite3
import sys
from pathlib import Path

GAME_SERVER = Path(__file__).resolve().parents[1] / 'server/GameServer'
COLUMNS = (('Mob', 'ClassType'), ('Mob', 'Brain'), ('ItemTemplate', 'ClassType'), ('ZonePoint', 'ClassType'),
           ('KeepPosition', 'ClassType'), ('LootGenerator', 'LootGeneratorClass'), ('Specialization', 'Implementation'),
           ('DataQuest', 'ClassType'))

# Brains without a class that do no harm: the monster's own class sets its brain, or it has always had the standard one.
HARMLESS = frozenset({
    'DOL.AI.Brain.DaySpawnBrain', 'DOL.AI.Brain.NightSpawnBrain', 'DOL.AI.Brain.JariBrain', 'DOL.AI.Brain.MortyBrain',
    'DOL.AI.Brain.WaterSpiderGleekBrain', 'DOL.AI.Brain.SocialBrain',
})

# A namespace, a class or a brace; comments and quotes are matched first, so that nothing inside them counts.
TOKEN = re.compile(r'//[^\n]*|/\*.*?\*/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\''
                   r'|\bnamespace\s+(?P<space>[\w.]+)\s*(?P<open>[{;])|\bclass\s+(?P<name>\w+)|(?P<brace>[{}])', re.S)


def classes_in(text: str) -> set[str]:
    found, spaces, depth = set(), [], 0
    for match in TOKEN.finditer(text):
        if match['space']:
            depth += match['open'] == '{'
            spaces.append((depth, match['space']))
        elif match['name']:
            found.add('.'.join([space for _, space in spaces] + [match['name']]))
        elif match['brace'] == '{':
            depth += 1
        elif match['brace']:
            depth -= 1
            spaces = [entry for entry in spaces if entry[0] <= depth]
    return found


def classes_in_code(folder: Path = GAME_SERVER) -> set[str]:
    return set().union(*(classes_in(path.read_text('utf-8-sig', errors='replace')) for path in folder.rglob('*.cs')))


def missing(con: sqlite3.Connection, known: set[str]) -> list[str]:
    """'Table.Column name (rows)' for every DOL class the world names and the server lacks."""
    tables = {name for name, in con.execute("SELECT name FROM sqlite_master WHERE type='table'")}
    lost = []
    for table, column in COLUMNS:
        if table not in tables:
            continue
        for name, rows in con.execute(f"SELECT {column}, COUNT(*) FROM {table} WHERE {column} LIKE 'DOL.%' GROUP BY 1 ORDER BY 1"):
            if name not in known and name not in HARMLESS:
                lost.append(f'{table}.{column} {name} ({rows})')
    return lost


def main(argv: list[str]) -> int:
    if len(argv) != 1:
        raise SystemExit(__doc__)
    con = sqlite3.connect(f'file:{Path(argv[0]).resolve().as_posix()}?mode=ro', uri=True)
    try:
        lost = missing(con, classes_in_code())
    finally:
        con.close()
    print('\n'.join(lost) if lost else 'Every class the world names is in the server.')
    return 1 if lost else 0


if __name__ == '__main__':
    raise SystemExit(main(sys.argv[1:]))
