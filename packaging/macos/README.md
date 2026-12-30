# DockWM for macOS · experimental preview

Build on the Mac that will run DockWM. The target is macOS 14 or newer. The script selects Apple silicon or Intel based on the current shell architecture. It requires the .NET 10 SDK and Apple command line tools with a macOS SDK. Check them with `dotnet --version` and `xcrun --find clang`.

From the extracted source folder or repository root, run

```bash
bash packaging/macos/build.sh
```

The last line gives the paths to DockWM.app and its ZIP under `artifacts/`. The app includes the .NET runtime. The script checks the native bridge before creating the ZIP. A local ad hoc signature is used. Downloaded builds have no Developer ID signature or Apple notarization and Gatekeeper may block them. Prefer building locally.

1. Copy the generated DockWM.app to Applications and open it. Look for **DockWM** in the menu bar.
2. If you trust this build, allow DockWM under **System Settings → Privacy & Security → Accessibility**. This grants broad control over other apps. See [Apple's guide](https://support.apple.com/guide/mac-help/allow-accessibility-apps-to-access-your-mac-mh43185/mac). A warning symbol beside DockWM indicates missing permission.
3. Choose **DockWM → Quit DockWM** to stop. Quit before replacing the app. You may need to grant access again after rebuilding. Quitting discards the layout and leaves your windows open.

## Check with four disposable TextEdit windows

Use separate windows in the same Space. Keep them out of full screen. Drag by the native title bar and release the mouse before Shift.

- Shift-drag A near the left edge. Check the blue half-screen preview. Drop B with Shift in the empty half.
- Shift-drag C to the lower edge of B. Drag the divider of A without Shift and check that B and C follow.
- Shift-drag D to the center of C. Hover at the pane's top edge to show the tabs. Click a tab to raise it. Drag a tab within the bar to reorder it. Release outside to cancel.
- Drag D normally to detach. Try docking again and release Shift first. The preview should disappear and D should stay floating.

## Present a pane

1. Use disposable sample windows first. Choose **DockWM → Present a pane** and select the pane by number and active app. Hover over the item to check the window title.
2. Allow screen recording for DockWM in **System Settings → Privacy & Security** if you trust this build. If macOS requests a restart, reopen DockWM and recreate the layout.
3. Check the output locally before sharing. In Teams, share only the **DockWM – Presentation** window. Use the yellow minimize button to send it behind your apps. Check the Teams preview again.
4. Click another DockWM tab in the selected pane to change what viewers see. Every tab you activate in that pane becomes visible to the audience.
5. Close **DockWM – Presentation** or select **Stop presenting** to end the presentation. Check that sharing has stopped in Teams.

DockWM matches the source by process, exact title and frame. Missing or ambiguous matches leave a black output. Check the output title for errors, then reselect the pane to retry. The picture can go black briefly while resizing or switching tabs. Closing or detaching the active window can expose the next tab. Removing the last window in the selected pane stops the output. The capture excludes audio. Native capture and Teams support are experimental and unverified.

### Local capture check

Quit DockWM and run the installed executable from Terminal after granting screen recording access.

```bash
/Applications/DockWM.app/Contents/MacOS/DockWM.Mac --test-share
```

Keep the pointer away from the sample windows. The test captures red and blue windows by their known window IDs and captures the covered output a second time. It checks color, dimensions, pause, resume and stop. It does not exercise Accessibility matching or Teams. Verify those separately using the steps above.

## Scope

This preview uses one layout on the first display you dock on. Quit and reopen after display configuration changes. Other Spaces, macOS full screen, Stage Manager and native tiling interactions are untested. macOS or the app may constrain window sizes or override a drop. DockWM tries to restore frames after a refused placement. Only standard movable and resizable Accessibility windows are eligible. Very quick gestures can be missed because DockWM samples mouse state.

Tabs overlap in the same area. The strip appears on hover and selection tracks clicks in the strip. There is no tab renaming, stack grip, automatic layout detection, automatic startup or update service. Native Mac interaction tests are still pending.
