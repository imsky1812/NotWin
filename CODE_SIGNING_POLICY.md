# Code signing policy

**Status: not active yet.** NotWin is preparing to apply to [SignPath Foundation](https://signpath.org), which signs
open-source projects for free. Until it is accepted, NotWin's releases are not signed by a known publisher, and setup
signs NotWin with a certificate made for your PC instead. The rest of this page applies from the first signed release.

Free code signing provided by [SignPath.io](https://signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

## What gets signed

- Only files built from this repository: NotWin's own programs and libraries, its package, its uninstaller and
  `NotWin-Setup.exe`. Files from Microsoft and .NET keep Microsoft's signatures.
- Only files built by [the GitHub workflow](.github/workflows/build.yml), never files built on someone's own PC.
- Every release is approved by hand before it is signed.

## Roles

| Role | Who |
|---|---|
| Committers and reviewers | [imsky1812](https://github.com/imsky1812) |
| Approvers | [imsky1812](https://github.com/imsky1812) |

Changes proposed by anyone else are reviewed by a committer before they are merged. Everyone with a role uses
multi-factor authentication on GitHub and on SignPath.

## Privacy policy

See [PRIVACY.md](PRIVACY.md) for exactly what NotWin sends, to whom and when.

## Reporting a problem

If a signed NotWin file does something it shouldn't, [open an issue](https://github.com/imsky1812/NotWin/issues), or
write to SignPath at support@signpath.io.
