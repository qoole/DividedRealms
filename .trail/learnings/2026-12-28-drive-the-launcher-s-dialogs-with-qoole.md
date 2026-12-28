---
title: "Drive the launcher's dialogs with BM_CLICK, not UI Automation Invoke"
author: Qoole
date: 2026-12-28
branch: main
cost: { minutes: 30, tokens: 169227 }
id: l-0601ddf3
scope: repo
status: active
src: agent
touches:
  - source/tools/OfflineDaoc.Launcher/Program.cs
  - source/tools/OfflineDaoc.Launcher/AccountsForm.cs
  - source/tools/OfflineDaoc.Launcher/HostForFriendsForm.cs
  - source/tools/OfflineDaoc.Launcher/JoinFriendForm.cs
  - source/tools/OfflineDaoc.Launcher/MainForm.cs
  - source/tools/OfflineDaoc.Launcher/PortableCredentials.cs
---

## Decided
Open the launcher's dialogs (Accounts, Host for Friends, Join Friend, message boxes) by posting BM_CLICK to the button's window handle, not with UI Automation Invoke.

## Tried and ruled out
`winapp ui invoke` on a button that calls ShowDialog: the Invoke call stays inside the modal loop. It holds winapp's desktop turn, later screenshots wait forever, and deep `inspect` of the dialog hangs (depth 2 still works). Killing the invoke process frees the turn, but the dialog's UIA tree stays unreadable.

## Watch out
Keyboard and click tests need the launcher in the foreground; Windows refuses `winapp ui focus` while the user is typing in another app. UIA-only verbs (invoke on sidebar pages, inspect, screenshot, set-value) work without it. The settings pages' scroll panel ignores `scroll-into-view`.

In the code: sidebar pages are plain WinForms buttons (MainForm.cs); OpenHostForFriends/OpenJoinFriend use form.ShowDialog(this). Helper used: EnumChildWindows to find the button by caption, then PostMessage(hwnd, BM_CLICK=0x00F5).
