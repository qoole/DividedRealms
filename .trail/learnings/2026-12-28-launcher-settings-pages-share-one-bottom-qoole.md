---
title: "Launcher settings pages share one bottom action bar, and Play always says PLAY"
author: Qoole
date: 2026-12-28
branch: fix/launcher-layout
cost: { minutes: 30, tokens: 221455 }
id: l-73b41e03
scope: repo
status: active
src: agent
touches:
  - source/tools/OfflineDaoc.Launcher/BattlegroundsPanel.cs
  - source/tools/OfflineDaoc.Launcher/GridTheme.cs
  - source/tools/OfflineDaoc.Launcher/MainForm.cs
  - source/tools/OfflineDaoc.Launcher/SettingsActionBar.cs
  - source/tools/OfflineDaoc.Launcher/ThemeControls.cs
  - source/tools/OfflineDaoc.Launcher.Tests/LauncherLayoutFixTests.cs
  - source/tools/OfflineDaoc.Launcher.Tests/OverlaySettingsTests.cs
  - source/tools/OfflineDaoc.Launcher/AccountsForm.cs
  - source/tools/OfflineDaoc.Launcher/BotGoalsSettingsControl.cs
  - source/tools/OfflineDaoc.Launcher/ExchangeSalesForm.cs
---

## Decided
- The owner chose (2026-12-28, from mockups) to keep the Play page's text-left / buttons-right row and raise the window's smallest width to 1100 px. PLAY always says PLAY; why it can't run and how to fix that go in the title and text beside it.
- The settings pages (Server rules, Living Server, Bot goals, Overlay) share one bottom bar: the whole message on the left, wrapping and growing the bar so nothing is cut off; gold RuneButtons on the right; Save off when saving can't work; the unsaved count in the message.
- Grids stretch to fill. Each column's designed width (or its heading, if wider) is its minimum, so a narrow window scrolls sideways instead of cutting text. Empty grids draw a message saying why. Every grid uses the dark stone style (no parchment).

## Tried and ruled out
- A stacked Play hero (button under the text) and a restyle-only pass for the settings pages, without a shared bar: the owner picked the layouts above.
- Hiding the invisible tab strip from screen readers by overriding the tab control's accessibility object: it also hid the shown page's contents from UI Automation. Reverted.

## Watch out
- A one-column TableLayoutPanel with no ColumnStyle sizes to its longest line and runs off the page (this was the Battlegrounds tab bug).
- Bot goals and Overlay save to JSON files, not the database. Saving creates the file's own folder, so Save is only off when the folder around that one is missing too.

In the code: SettingsActionBar.cs + SettingsActionBar.Designer.cs (bar; Designer-safe), GridTheme.cs (FillColumns, ShowWhenEmpty, ApplyDark), MainForm.UpdateHome / NotSetUp, LauncherLayoutFixTests.cs. Check with: dotnet run --project source/tools/LauncherLayoutCheck -c Release.
