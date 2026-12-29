# Code signing policy

DockWM is an MIT-licensed Windows utility maintained by [Benjamin Dufour](https://github.com/benjamindufourdargos) with support from Dargos.

Versions 0.1.0 through 0.1.7 are unsigned. We have applied to the SignPath Foundation program. The planned attribution for approved releases is “Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).” This applies only to releases that carry a valid signature.

## Who can approve a release?

Benjamin Dufour is the committer, reviewer for outside contributions and release approver. Contributors submit changes through pull requests. The maintainer reviews external changes, including build scripts and dependencies, before merging. Anyone with signing or repository write access must use multi-factor authentication.

## What gets signed?

The [Windows workflow](../.github/workflows/windows.yml) builds from [public source](https://github.com/benjamindufourdargos/dockwm) and runs the tests. Pull requests and branch builds cannot request a signature. Once signing is enabled, a version tag submits the installer for manual approval. The approver checks the tag, source changes, workflow and build results before authorizing a request.

Only DockWM's executable, its two assemblies and the Windows installer are in scope. Bundled Microsoft runtime files keep their original signatures. While SignPath is disabled, the workflow publishes the unsigned MSI with a warning and its SHA-256 checksum. When signing is enabled, publication requires a verified signature and a checksum of the signed MSI. A failed or skipped signing request then blocks publication.

See our [privacy policy](privacy.md) for details about update requests and presentation capture.
