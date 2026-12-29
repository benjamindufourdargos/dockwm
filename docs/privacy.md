# DockWM privacy policy

DockWM has no accounts, analytics or crash reporting service. The maintainer and Dargos do not operate a server for the app.

## Window management and presentation

DockWM uses Windows events, window handles, app names, titles and positions locally to arrange windows and display tabs. DockWM uses local display identifiers to match reconnected monitors. Layouts are kept in memory and disappear when you quit. DockWM reads the automatic detection preference if an earlier version saved it in your Windows user registry.

When you start a presentation, Windows Graphics Capture mirrors the active window of the chosen pane into a local window. DockWM does not record or upload those frames. If you share that window in Teams or another meeting app, the meeting service handles the transmission under its own privacy policy. Switching tabs can reveal the next window to participants.

## Updates

The MSI edition from 0.1.1 checks GitHub Releases at startup, every 24 hours and on manual request. It automatically downloads newer stable installers. GitHub and its download infrastructure receive normal web request information including your IP address. The release check sends the DockWM version in the User-Agent header. The requests contain no window titles, layouts or presentation content. See the [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement).

Downloaded installers and a protected record of a scheduled update can be stored in `%LOCALAPPDATA%\DockWM\Updates`. You can cancel a scheduled installation in the tray menu. Quitting DockWM stops periodic checks. The MSI edition has no separate switch for automatic checks. Builds run from source and copies created with `Install-Startup.ps1` skip them.

For questions, open a [public issue](https://github.com/benjamindufourdargos/dockwm/issues) without including sensitive window titles, screenshots or other personal data.
