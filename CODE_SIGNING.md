# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

## What is signed

Only MeowKey's own release files: `MeowKey.exe` and the installer `MeowKey-Setup.exe`. Both are
built from the source code in this repository by the [release workflow](.github/workflows/release.yml)
on GitHub-hosted runners, when a version tag is pushed. Nothing built on a personal computer is
signed. Every signing request is approved by hand before it is signed.

## Team roles

- Committers and reviewers: [millad221](https://github.com/millad221)
- Approvers: [millad221](https://github.com/millad221)

Changes from anyone else (pull requests) are reviewed by a committer before they are merged.
Everyone with access to this repository or to SignPath uses multi-factor authentication.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically
requested by the user or the person installing or operating it.

In detail:

- **Update check.** When "Check for updates" is on (Settings → General), MeowKey asks GitHub
  (`api.github.com`) at most once a day whether there is a newer release, and downloads it from
  GitHub only if you click to update. The request carries nothing about you but what any web
  request does (your IP address) and MeowKey's version number. Turn the setting off and MeowKey
  makes no network connections at all.
- **Microphone and camera.** Both are off unless you turn them on. Sound and pictures are
  analysed on your computer only, never recorded to disk (except the short voice profile of the
  cat's name you teach it, kept in your own settings folder) and never sent anywhere.
- **Keyboard and mouse. MeowKey is not a keylogger.** It uses each key press only to move the
  cat's paw in that instant, and never records, saves or sends what you type. In a password box the
  cat covers its eyes and keys are neither shown nor counted; MeowKey only asks Windows whether the
  focused box is a password box and never reads it. Only plain numbers (keys pressed today) are kept.
- **No telemetry, ads or accounts.** Settings and statistics stay in `%AppData%\MeowKey`.

## Uninstalling

MeowKey can be removed from Windows Settings → Apps, like any other program. Your settings
folder `%AppData%\MeowKey` can then be deleted by hand.
