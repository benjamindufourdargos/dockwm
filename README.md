# DockWM

**Hold Shift to dock a window. Drag normally to move it.** DockWM gives Windows apps the split panes and tabs you know from an IDE. Opening another app leaves your layout alone.

On an ultrawide monitor, you can also [present one pane in Teams](#present-one-pane-in-teams). Switch between a dashboard and a spreadsheet without asking everyone to read your entire desktop or restarting the share.

![Terminal docks beside Code and Analytics joins Website as a tab. In Teams, the presenter chooses Share → Window → DockWM – Presentation. The amber highlight follows the pointer from Terminal to Analytics. The presenter clicks the highlighted pane, switches to Website, adds Excel and returns to Analytics without restarting the share.](docs/dockwm.gif)

*Illustrated demo with sample data. The final scene shows your desktop on the left and the audience’s view on the right.*

[Windows](#install-on-windows-x64) · [macOS preview](#macos-preview) · [Try it](#try-it) · [Mouse controls](#mouse-controls) · [Presentation mode](#present-one-pane-in-teams) · [Run at sign-in](#run-at-sign-in) · [Development](#development) · [MIT license](LICENSE)

## macOS preview

Experimental Apple silicon and Intel ZIPs are available separately from successful [macOS preview builds](https://github.com/benjamindufourdargos/dockwm/actions/workflows/macos.yml).

The [Mac preview](packaging/macos/README.md) targets macOS 14 or later. The app includes .NET and requires Accessibility access. [Presenting a pane on Mac](packaging/macos/README.md#present-a-pane) also requires Screen Recording permission. Builds are not notarized. Native interactions and Teams compatibility still need validation. The installer, demo and detailed controls below apply to Windows.

## Install on Windows x64

[**Download DockWM for Windows x64**](https://github.com/benjamindufourdargos/dockwm/releases/latest/download/DockWM-Setup-x64.msi) · [SHA-256](https://github.com/benjamindufourdargos/dockwm/releases/latest/download/DockWM-Setup-x64.msi.sha256)

Double-click the downloaded MSI. The installer includes .NET, installs for your user account, starts DockWM immediately and adds it to your sign-in apps. Find DockWM in the notification area.

You can also open PowerShell in the folder containing the MSI and run this command.

```powershell
msiexec.exe /i ".\DockWM-Setup-x64.msi" /passive /norestart
```

Append `AUTOSTART=0` to skip automatic startup or `LAUNCH=0` to skip opening DockWM immediately. Quit any running copy before updating. To uninstall, choose **Quit DockWM** in the tray menu, then remove **DockWM** in Windows Settings → Apps.

[Code signing policy](docs/code-signing.md) · [Privacy policy](docs/privacy.md)

DockWM has applied for free code signing through [SignPath Foundation](https://signpath.org/). Check the [release notes](https://github.com/benjamindufourdargos/dockwm/releases/latest) for signing status. Windows may display an unknown publisher warning for unsigned installers. DockWM is not in the public WinGet catalog yet. See [packaging instructions](packaging/README.md) to build the MSI.

Left-click or right-click the DockWM tray icon to see the running version and edition (MSI or local build) at the top of the menu. Select **View on GitHub** to open the project in your browser.

### Updates

If you installed 0.1.0, quit DockWM and run the latest MSI once to enable updates. Starting with 0.1.1, the MSI edition checks GitHub Releases at startup and every 24 hours. You can also click the tray icon and select **Check for updates**.

DockWM downloads new stable releases in the background and verifies the MSI against the SHA-256 digest from GitHub. Choose an action in the Windows notification or use the tray menu. Ignoring the notification leaves DockWM running and you will get a reminder at the next daily check.

- **Update on exit** queues the update for **Quit DockWM**, sign-out, shutdown or restart. Uncheck the option in the tray menu to cancel. DockWM stays closed after a manual quit.
- **Update now** closes DockWM, installs the update and reopens it immediately. Your applications stay open. DockWM can recognize some arrangements again when it starts.

Windows can interrupt the installer during shutdown. In that case DockWM retries the approved update on its next launch before managing windows. Updates use Windows PowerShell and Windows Installer. Source builds and the startup script do not check for updates.

## Try it

To run the demo from source, you need Windows 11 or Windows 10 version 2004 or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

Clone or download this repository, open PowerShell in its root directory, and start the four-window demo.

```powershell
dotnet run --project src/DockWM.Win -- --demo
```

The demo manages only its four sample windows. **Hold Shift and drag by the title bar.** The blue rectangle shows where the window will land. Release the mouse button first, then Shift.

| Drag | Drop | Result |
| --- | --- | --- |
| A | Near the left edge of the screen | A takes the left half. |
| B | Anywhere in the empty half | B fills the right half. |
| C | Near the bottom of B | The right pane splits into two rows. |
| D | In the center of C | C and D become tabs in the same pane. |

Drag the right edge of A. Both panes on the right follow the divider. If a sample window gets covered, use **Alt + Tab** to bring it back.

### Use your own windows

Press **Ctrl + C** in the demo console, then run DockWM without the demo flag.

```powershell
dotnet run --project src/DockWM.Win
```

You can dock apps that are already open. To quit, press **Ctrl + C** or click the DockWM tray icon and choose **Quit DockWM**. Your apps stay open. DockWM does not save layouts between sessions.

## Mouse controls

DockWM uses standard WPF tabs with the Windows system theme. WPF sizes each tab to its title. Use the scroll arrows when the tabs no longer fit on one line. Starting with 0.1.3, the space around the tabs is transparent. Windows behind it remain visible and clickable. Inactive tabs have a neutral background and a thin accent outline inside their edges. The active tab has a solid accent fill and a semibold label. Dragging a tab moves it immediately without switching to it.

| Action | Gesture |
| --- | --- |
| Fill the work area | On a display with no docked panes, Shift-drag a window to the center. If a layout already exists, the pointer targets the pane underneath. |
| Start with half the screen | Shift-drag the first window toward any edge. The other half stays available. |
| Split an occupied pane | Shift-drag a window toward one of the pane’s four edges. |
| Add a tab | Shift-drag a window to the center of an occupied pane. |
| Cancel a drop | Release Shift before releasing the mouse button. |
| Resize neighboring panes | Drag a shared edge without Shift. |
| Show tabs | Hover briefly over the top edge of a stack or hold **Shift** within its top 120 pixels. The tabs stay above their stack and below unrelated foreground windows. When you move away, only the bottom five pixels remain visible. Clicks pass through this strip and the window keeps its full height. |
| Identify a window | Tabs prefer your custom label, then the Windows app catalog name matched by app ID or an unambiguous direct shortcut. Fallbacks are the file description, product name and process name, in that order. Hover over a tab to see the current window title. |
| Rename a tab | Double-click a tab to edit its current window title or your previous label. Press Enter to save, Esc to cancel, or clear the field and press Enter to restore the app name. The label follows the window across panes until the window or DockWM closes. |
| Reorder tabs | Drag a tab along its strip. Press Esc or release outside the strip to cancel. |
| Close a window | Closing a window or hiding it to the system tray removes its tab. When the last tab leaves, the neighboring pane expands. Minimizing a window keeps its tab. |
| Move a whole stack | Hold Shift to reveal the six-dot grip on the left of the tab strip. Drag the grip to a pane or another display. Release the mouse button first. |
| Merge stacks | Drop the grip in the center of another pane. The incoming tabs follow the existing tabs in their original order. The incoming selection stays active. |
| Detach a window | Drag its native title bar without Shift. |
| Minimize a window on Windows | The window leaves its stack or frees its pane for neighboring panes. Restoring it uses the same automatic detection as opening a window. If no pane matches, it stays floating. |

After a single-window drop, DockWM checks the actual window positions after about 40 ms. If an app overrides its placement, DockWM retries once after about 120 ms and tries to restore the previous positions after 350 ms if the drop still fails.

As soon as you drag the grip, the stack floats under the pointer and neighboring panes reclaim its space. The blue rectangle uses the expanded panes, just as when docking a single window. You can drop anywhere in the new layout, including the space the stack just left. Press Esc or release Shift first to restore the previous layout. Dragging a native title bar still moves just one window.

## Multiple displays

Each extended display has its own layout. Shift-drag a window to another display to dock it under the pointer. Drag normally to leave it floating. Only the neighbors in the original pane's layout reclaim its space. Mirrored displays share a single desktop surface.

When Windows disconnects a display, DockWM keeps its layout in memory and lets Windows relocate its apps. Close a window or drag it elsewhere to remove it from that sleeping layout. Reconnecting the same display during the session restores the remaining panes when possible. A change of connector or driver can change the display identity. Turning off a monitor only suspends its dock if Windows reports it disconnected.

DockWM adjusts pane proportions to the current work area, including after a resolution or orientation change. After a display change, wake or laptop lid reopening, DockWM checks docked windows for about four seconds. This lets it correct gaps if Windows moves a window again after restoring it. Checks wait for an ongoing drag to finish. If an app keeps refusing the layout, DockWM tries to return the windows to their previous positions and releases that layout.

## Detect existing layouts

By default, DockWM checks each display at startup and newly connected displays without a remembered layout. It first looks for complete rectangular layouts, including nested splits. Shared edges must match within two physical pixels. At the outer edges of the work area, DockWM accepts gaps up to 12 pixels at 100% scaling, adjusted for each display's DPI.

If the layout is incomplete, DockWM starts with windows touching three edges, then two, then one. It preserves their dimensions where possible, closes small gaps at the outer edges and leaves unused space available for drops. A window covering all four edges, including a maximized window, creates a single full-size dock only if no more specific dock exists. A maximized window stays maximized until you split that dock.

When reconstructing a layout, windows away from the edges must overlap a recognized pane or half-screen area by at least 80% of both areas. Identical frames become tabs with the frontmost window selected. Minimized, topmost and tool windows are excluded. Ambiguous arrangements may be skipped. Ordinary dragging never triggers edge detection.

When a window opens, DockWM checks whether it covers at least 70% of an existing pane and at least 70% of the window lies inside that pane. If both conditions hold, DockWM fits only the new window to the pane, filling an empty pane or joining the existing tabs. Other windows stay in place. DockWM skips the pane selected for presentation and does not remember placements by app.

DockWM respects an earlier choice to disable automatic detection. Quitting discards all layouts, including sleeping ones.

After a display change, DockWM waits for Windows to finish restoring positions. It checks newly visible or repositioned floating windows against existing panes using the same 70% rule. Windows you moved or resized during these checks stay under your control.

## Present one pane in Teams

![An editor stays on the left of the desktop. The audience sees only the dashboard from the tabbed pane on the right.](docs/presentation.svg)

1. Dock the app you want to share. You can start with one window or a pane that already has tabs.
2. In Teams or another meeting app, choose **Share → Window → DockWM – Presentation**. DockWM keeps one window ready at the bottom edge of the screen without capturing any pane. Viewers may see the standby message until you select a pane.
3. When the meeting app activates DockWM, move the pointer over your docked panes. The pane under the pointer lights up in amber. Click it to present its active tab. Press **Esc** or right-click to cancel.

Selection uses the pane boundaries across connected displays. A floating window over a pane is ignored. The selection click does not reach the app underneath. Releasing over another pane, switching apps or changing the active tab during the click cancels the selection.

The taskbar button appears as soon as the meeting app brings DockWM to the foreground, before you choose a pane. It stays available during presentation. Canceling pane selection closes the shared window so the meeting app can end that share. To retry, choose **Share → Window → DockWM – Presentation** again. DockWM creates a fresh standby window for the next attempt. Your meeting app must list the standby window and activate it to start pane selection.

If there are no docked panes when you activate the presentation, **No docked panes available** appears in the center of the screen. Viewers see that message while you build your layout. Dock as many windows as you like, then click the presentation window or its taskbar button to check for panes again. Hover to highlight a pane and click to present it. DockWM never selects the first new pane automatically. Click **×** to return to standby. The same message appears if the last pane closes during capture.

To add another window during the presentation, hold **Shift** and drag its title bar to the center of the shared pane. The audience sees the new tab as soon as you drop it. You can switch between tabs without restarting the share.

Point directly at the original app. DockWM includes its pointer in the shared image. In the background, the shared window contains only the video at the source resolution.

Disconnecting the source display stops capture. After reconnecting, activate **DockWM – Presentation** and select a pane again. Switch tabs to change what the audience sees. To show a different pane, stop presenting in DockWM and select **DockWM – Presentation** again in your meeting app.

The presentation follows a stack when you move it using the grip. If the selected pane disappears, capture stops. Merging either stack involved in a presentation stops capture. Check the active tab, then activate the presentation window and select the combined pane.

> [!IMPORTANT]
> Every tab you activate in the selected pane becomes visible to the audience. Stop sharing in your meeting app before opening sensitive content.

During a presentation, click **DockWM – Presentation** on the Windows taskbar to inspect the preview. Hover over the preview to show its controls over the image. Viewers can see the controls until half a second after the pointer leaves. Switching apps leaves the preview in place. Click **Minimize** to send it behind your apps at the bottom edge while keeping the full image available to Teams.

Stopping the share in your meeting app ends transmission, but DockWM keeps capturing locally. Choose **Stop presenting** in the DockWM tray menu or click **×** on the preview to release the capture, remove the taskbar button and return the window to standby.

Press **Esc** while the presentation window has focus to close it. DockWM stops local capture and creates a new standby window in the background, just like closing from the taskbar or pressing **Alt+F4**. When the shared app has focus, **Esc** stays with that app.

Stopping DockWM's capture does not end the meeting share. If you leave the share running, viewers will see the next pane you select.

DockWM uses Windows Graphics Capture to mirror the active window locally. It does not record or transmit the frames. Other floating windows, separate dialogs and audio are outside the DockWM capture. Protected content may appear black.

## Run at sign-in

The MSI already enables this by default. If you run from source instead, exit DockWM, then run the [installation script](Install-Startup.ps1) from the repository root.

```powershell
.\Install-Startup.ps1
```

The script starts DockWM immediately and registers it for future sign-ins. Look for its icon in the Windows notification area. It publishes a console-free copy to `%LOCALAPPDATA%\Programs\DockWM` and adds `DockWM.lnk` to your personal Startup folder. To update that copy, quit DockWM and rerun the script.

To disable automatic startup, press **Win + R**, enter `shell:startup`, and remove `DockWM.lnk`. To uninstall the published copy, quit DockWM and delete the installation directory above.

## Known limitations

- Some apps reject small panes even when you can resize them manually to the same dimensions. The blue preview may appear before the drop fails.
- Presentation updates can lag after the source resolution changes. Check the Teams preview after resizing your pane.
- Tabs can be reordered within their own strip. To move a tab to another pane, activate it and Shift-drag the window’s title bar.

## Development

[DockWM.Core](src/DockWM.Core/) runs the same [desktop engine](src/DockWM.Core/Desktop.cs) on Windows and macOS. It handles docking, placement verification, resizing, display recovery, stack moves, tab interactions and presentation tracking. Both applications use the same release metadata and download verification rules. Each platform implements [IWindowSystem](src/DockWM.Core/IWindowSystem.cs) for native window operations. [DockWM.Win](src/DockWM.Win/) handles Win32 window events, WPF overlays and presentation capture. [DockWM.Mac](src/DockWM.Mac/) handles native macOS window controls and capture.

On Windows, run the following from the repository root with the .NET 10 SDK.

```powershell
dotnet build
dotnet test
```

The solution groups the xUnit projects under [tests](tests/). The default command excludes interactive tests.

| Project | Coverage |
| --- | --- |
| [DockWM.Core.Tests](tests/DockWM.Core.Tests/) | Desktop gestures, placement retries, layout, tab order, pane selection, presentation and release verification |
| [DockWM.Win.Tests](tests/DockWM.Win.Tests/) | Windows installer arguments and launch behavior, plus interactive docking and capture |
| [DockWM.Mac.Tests](tests/DockWM.Mac.Tests/) | Simulated placement and package selection, native callbacks and packaged library checks on macOS, and interactive capture |

To run the shared tests alone on any platform, use `dotnet test tests/DockWM.Core.Tests`. See [macOS development](packaging/macos/README.md#local-capture-check) for the Mac commands.

For Windows integration tests, quit DockWM and leave the desktop unlocked. Each test opens dedicated sample windows in a separate process. Avoid switching focus during the run.

```powershell
dotnet test tests/DockWM.Win.Tests --filter Category=Integration
```

Run `dotnet test tests/DockWM.Win.Tests --filter FullyQualifiedName~WindowsDesktopTests.Minimize` to check that neighbors expand on minimize and restored windows float or rejoin a matching pane.

Use `--filter FullyQualifiedName~WindowsDesktopTests.Docking` or `--filter FullyQualifiedName~WindowsDesktopTests.Sharing` to run a single scenario. Docking covers layout detection, resizing, tabs and simulated display reconnection. Sharing verifies tab switching, full occlusion, resolution changes and source display loss through a second local capture. It does not start a Teams meeting.

When reporting an issue, include your Windows version, display scaling, affected app and steps to reproduce it. For a failed drop, mention whether the blue preview appeared.

## License

[MIT](LICENSE) © 2026 Benjamin Dufour
