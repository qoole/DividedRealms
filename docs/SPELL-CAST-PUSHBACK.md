# Hits on a caster: delay or interrupt

What a hit does to the spell of a player, a companion or an autonomous gamebot is a choice: **Hits only delay spells** on
the launcher's Server settings page, under COMBAT (server property `spell_damage_pushback`, category `spells`). All three
always follow the same setting. Monsters and pets, the Necromancer servant included, are always interrupted.

## On (default): delay

This is this project's own rule. Each damaging hit adds 0.5 s to the spell, up to 1 s, and the spell still goes off. There
is no lockout for the next spell. Misses, blocks, absorbed hits, resisted damage spells and damage-over-time ticks do
nothing. Stuns, mez, taunts and most debuffs still interrupt.

## Off: interrupt, as in the original game

- A hit can interrupt the spell. The chance is 100% at equal level and 5% lower for each level the attacker is below the
  caster. The 5% is OpenDAoC's number; only "level-based" is known of the original.
- The server looks once, halfway through the cast. If the caster was hit shortly before, the spell fails and a lockout of
  2.2 s follows. A hit after that point lets the spell finish, but can stop the next one.
- A melee swing threatens the spell even when it misses. A missed or bladeturned arrow, a missed bolt and a resisted
  spell don't (patch 1.34).
- A damage-over-time spell interrupts when it lands, not with its ticks. No clear rule for ticks was found.
- Drawing a bow is interrupted by hits too.
- Bots fall back to melee when something next to them has just hit them.

## Both

Instant spells, uninterruptible spells, Quickcast, Mastery of Concentration and Facilitate Painworking protect the spell.
Moving still breaks it, and a melee swing of your own still delays your next spell.

| Property | Default | Meaning |
|---|---:|---|
| `spell_damage_pushback` | True | True: delay. False: interrupt |
| `spell_damage_pushback_per_hit` | 500 | Milliseconds added per hit |
| `spell_damage_pushback_cap` | 1000 | Most milliseconds added per cast |

The server reads the setting when it starts. Tests: `UT_SpellCastPushback`. Neither rule has been checked in game since
the merge with OpenDAoC-Core.
