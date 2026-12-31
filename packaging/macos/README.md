# DockWM for macOS · experimental preview

## Install the preview

Use macOS 14 or later. In **Apple menu → About This Mac**, look for the chip or processor. Choose `DockWM-macOS-arm64.zip` for Apple silicon or `DockWM-macOS-x64.zip` for Intel. Double-click the ZIP in Finder. The .NET runtime is included.

These builds use an ad hoc signature. They have no Apple Developer ID signature or notarization. Gatekeeper may block downloaded copies. Only open a build you trust. See [Apple's guidance](https://support.apple.com/en-us/102445).

1. Copy the generated DockWM.app to Applications and open it. Look for **DockWM** in the menu bar.
2. If you trust this build, allow DockWM under **System Settings → Privacy & Security → Accessibility**. This grants broad control over other apps. See [Apple's guide](https://support.apple.com/guide/mac-help/allow-accessibility-apps-to-access-your-mac-mh43185/mac). A warning symbol beside DockWM indicates missing permission.
3. Choose **DockWM → Quit DockWM** to stop. Quit before replacing the app. You may need to grant access again after rebuilding. Quitting discards the layout and leaves your windows open.

## Check with four disposable TextEdit windows

Use separate windows in the same Space. Keep them out of full screen. Drag by the native title bar and release the mouse before Shift.

- Shift-drag A near the left edge. Check the blue half-screen preview. Drop B with Shift in the empty half.
- Shift-drag C to the lower edge of B. Drag the divider of A without Shift and check that B and C follow.
- Shift-drag D to the center of C. Hover at the pane's top edge for 150 ms to show the tabs, or hold Shift within the top 120 points for immediate access. Click a tab to raise it. Drag a tab past the midpoint of its neighbor to reorder it. Release outside to cancel.
- Drag D normally to detach. Try docking again and release Shift first. The preview should disappear and D should stay floating.

### Troubleshoot a failed drop

DockWM uses the mouse-up event to check Shift and the pointer position. If the event is unavailable, DockWM uses the first sample with the button up. For a single-window drop, DockWM checks that the frame stays in place for about 80 ms after the first matching sample. It retries mismatched frames once after about 120 ms. At about 350 ms it accepts a matching frame or tries to restore the previous frames. Starting a new gesture ends the check early.

Quit DockWM first. Run this command in Terminal and reproduce the drop with a disposable TextEdit window.

```bash
/Applications/DockWM.app/Contents/MacOS/DockWM.Mac --diagnose-drops
```

Try both release orders. Releasing the mouse first with Shift held should commit the drop. Releasing Shift first should cancel it. Terminal shows the event source (`native=True` for mouse-up), Shift state, pointer and window coordinates, local window IDs, Accessibility write errors and the outcome. Review the output before sharing it. DockWM does not include window titles in these diagnostics. Quit and reopen normally to disable them.

## Displays and tabs

Each connected display has an independent layout. On launch and when a new display appears, DockWM looks for existing splits and aligned windows. It can adjust matching frames to the work area. It keeps disconnected layouts in memory and tries to restore them if the same display returns. Closing a window or dragging it away removes it from its previous layout.

- Double-click a tab to name it. Save an empty name to use the app name again. Labels last until the window or DockWM closes.
- Hold Shift near the top of a stack and drag the grip to move all tabs to another pane or screen. Release the mouse first. A center drop merges stacks. Press Esc or release Shift first to cancel.
- Drag an ordinary title bar to detach that window. Shift-drag it to dock it on another display.

## Present a pane

1. Dock a disposable sample window first. Allow Screen Recording for DockWM in **System Settings → Privacy & Security** if you trust this build. If macOS requests a restart, reopen DockWM and recreate the layout.
2. In Teams, choose **Share → Window → DockWM – Presentation**. The standby window sits behind other apps at the bottom of the main screen. It shows a message and captures nothing until you choose a pane.
3. When Teams activates the window, hover over a docked pane and click the amber highlight. If Teams does not activate it, choose **DockWM → Select a pane…** in the Mac menu bar. If Teams does not list the standby window, select a pane first and then share the presentation window.
4. Check the Teams preview. Changing tabs or adding a tab to the selected pane changes what the audience sees immediately. Choose **DockWM → Show presentation** to inspect the output. The yellow minimize button sends the output behind other apps.
5. Stop sharing in Teams and choose **Stop presenting** in DockWM. This keeps the same window in standby. If the meeting is still sharing it, the audience can see the next pane you select.

Press **Esc** while the presentation window has focus or click its red close button to stop local capture and close the shared window. Canceling pane selection also closes that window. DockWM creates a fresh standby window in the background. Select it again in your meeting app to share another pane. When the shared app has focus, **Esc** stays with that app.

Selection uses pane geometry across displays and ignores floating windows. Press **Esc**, right-click, switch apps or release over another pane to cancel. When no panes are available, dock a window and activate the presentation again. DockWM never automatically selects a new pane.

DockWM matches the source by process, exact title and frame. Missing or ambiguous matches leave a black output. Check the output title for errors, then stop presenting and reselect the pane to retry. The picture can go black briefly while resizing or switching tabs. Closing or detaching the active window can expose the next tab. Removing the last window in the selected pane returns the output to standby. The capture excludes audio. Native capture and Teams support are experimental and unverified.

### Local capture check

Quit DockWM and run the xUnit capture test from the repository root on an interactive Mac with the .NET 10 SDK and Apple command line tools. Allow Screen Recording for the test process or Terminal when prompted.

```bash
dotnet test tests/DockWM.Mac.Tests -c Release --filter Category=Integration
```

Keep the pointer away from the sample windows. The test captures red and blue windows by their known window IDs and captures the covered output a second time. It checks standby window identity, color, dimensions and stop. It does not exercise interactive pane selection, Accessibility matching or Teams. Verify those separately using the steps above.

## Login and updates

**Open at login** is optional. macOS may require approval in Login Items.

The app checks the latest stable GitHub release at startup and daily. **Check for updates** runs the same check. If a newer release contains a matching Mac ZIP, DockWM downloads it to a temporary directory, verifies its GitHub SHA-256 digest and checks the bundle signature. Choose **Install DockWM…** and confirm to replace the app and restart. Layouts and presentations end on restart. Installation requires write access to the app location. Permissions may need to be granted again.

The [macOS preview workflow](https://github.com/benjamindufourdargos/dockwm/actions/workflows/macos.yml) builds both ZIPs on pushes to `main` and pull requests targeting `main`. These artifacts do not trigger updates. Publishing a compatible ZIP in a stable release is a separate step.

## Build from source

On a Mac with the .NET 10 SDK and Apple command line tools, run these commands from the repository root.

```bash
dotnet test tests/DockWM.Core.Tests -c Release
dotnet test tests/DockWM.Mac.Tests -c Release
bash packaging/macos/build.sh
```

The script defaults to the current shell architecture. Pass `arm64` or `x64` to cross-compile. It checks signatures and architectures before and after ZIP extraction. Output is under `artifacts/osx-<architecture>/`. GitHub Actions creates both ZIPs on one Intel Mac. Both Intel and Apple silicon jobs run simulated placement tests, check native callbacks and exported functions, and exercise the packaged library with an invalid window ID. These checks do not move real windows or require Accessibility permission.

## Limitations

Only standard movable and resizable Accessibility windows are eligible. Some apps constrain window sizes or override drops. DockWM tries to restore frames after a refused placement. Rapid gestures can be missed. Windows in other Spaces, full screen, Stage Manager and native tiling interactions are untested. Selection follows clicks in the tab strip. Merging a presented stack or disconnecting its display stops the presentation. Select the intended pane again before sharing. Validate capture, login, updates and gestures on a Mac before relying on them.
