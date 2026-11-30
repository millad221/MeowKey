# MeowKey

A cute desktop cat for Windows that sits at a tiny desk and types along with you.
Every key you press is pressed by the right paw on its own little keyboard, its mouse
follows your pointer, and when you step away it yawns, grooms itself and falls asleep.

**English** · [فارسی](README.fa.md) · [Español](README.es.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [Português](README.pt.md) · [Русский](README.ru.md) · [Türkçe](README.tr.md) · [العربية](README.ar.md) · [हिन्दी](README.hi.md) · [中文](README.zh.md) · [日本語](README.ja.md)

![Breeds](docs/images/breeds.png)

## Features

- **Types with you** – the correct paw presses the matching key, which lights up. The keyboard
  faces the cat, in 3D, so its letters read upside-down to you.
- **Uses its mouse** – the mini mouse moves with your real pointer; clicks press the right button
  and scrolling turns the wheel.
- **Behaves like a real cat** – blinks, breathes, follows the pointer with its eyes, tilts its head
  when curious, bats at a pointer wiggled in front of its face, startles at a sudden click, gets
  excited when you type fast, grumpy when you click frantically, yawns, stretches after a nap,
  grooms its paw and face, snores, and purrs and kneads when you pet its head.
- **Roams your screen** – turn on *Roam the screen* and the cat leaves its desk: it walks and
  runs along the tops of your windows and the taskbar, jumps from one window to another, chases
  the mouse pointer, rides a window you drag, falls when its window closes, and curls up to sleep.
  Pick it up and throw it, and it lands on its feet.
- **Every kind of cat** – 12 breeds, 15 coat patterns, 14 accessories, a colour picker for every
  part, a random-cat button, and your own cats saved by name.
- **Your own pet** – choose *From a photo* in Settings → Cat, draw a box around your cat's face and
  click one of its eyes. MeowKey copies the fur colours, the eye colour and the cat's own markings
  (stripes, mask, blaze, white muzzle and chest, patches) onto the character, in its cartoon style.
- **Food, water and a litter box** – put bowls and a litter box anywhere on the screen
  (Settings → Care). The cat gets hungry, thirsty and needs the box now and then; it gets up,
  even from its desk, walks over, eats, drinks or goes, and comes back. An empty bowl or a dirty
  box makes it ask with a little thought bubble, and it also asks to be petted. Click a bowl to
  refill it.
- **Talk to it** – give your cat a name and teach it to recognise that name in your voice: when
  you call it, it looks up at you, pleased, and answers. With the camera on, wave to say hello
  (it waves a paw back), stroke the air slowly to pet it, or sweep your hand up to lift it.
  Microphone and camera are off unless you turn them on (Settings → Interaction).
- **Can be startled** – a sudden bang or a big quick movement may frighten it: ears flat, tail
  puffed, it turns away, maybe hisses, and while roaming it arches its back. It only happens now
  and then, never while you pet it, and less each time it happens again soon (it gets used to it).
- **Updates inside the app** – MeowKey tells you when a new version is out and installs it with
  one click; your settings and cats are kept.
- **Stays out of the way** – click-through on empty areas, a lock mode where all clicks pass
  through, adjustable size and opacity, always-on-top, green-screen mode for streaming.
- **Privacy mode** – shows only which hand typed, never the real key.
- **Typing stats** – keys, clicks and words per minute (only counts are stored).
- **Tiny footprint** – a single native exe, about 25 MB of RAM and well under 1% CPU while idle.
  Rendering is GPU-accelerated and drops to a low frame rate when nothing moves.
- **12 languages** – English, Persian, Spanish, French, German, Portuguese, Russian, Turkish,
  Arabic, Hindi, Chinese and Japanese; more can be added with a single file (see below).

| | | |
|---|---|---|
| ![Typing](docs/images/typing.png) | ![Mouse](docs/images/mouse.png) | ![Yawn](docs/images/yawn.png) |
| ![Grooming](docs/images/grooming.png) | ![Sleeping](docs/images/sleeping.png) | ![Accessories](docs/images/accessories.png) |

![Roaming poses](docs/images/roaming.png)

## Install

Download `MeowKey-Setup.exe` from the [latest release](../../releases/latest) and run it.
It installs for the current user only (no admin rights needed). Windows 10 or 11, 64-bit.

Right-click the cat or its tray icon for the menu; double-click the tray icon for settings.

| Shortcut | Action |
|---|---|
| `Ctrl+Alt+L` | Lock (clicks pass through the cat) |
| `Ctrl+Alt+P` | Privacy mode |
| `Ctrl+Alt+H` | Show / hide |

Shortcuts can be changed in Settings → Shortcuts.

## Privacy

**MeowKey is not a keylogger.** It uses each key press only to move the cat's paw, in that instant.
It never records, saves or sends what you type: no keys, no text, no passwords. When you type into a
password box the cat covers its eyes with its paws, stops showing your keys and doesn't even count
them. To know it's a password box, MeowKey only asks Windows that one yes/no question; it never reads
the box. The only things it keeps are its own settings and a few plain numbers (such as how many keys
you pressed today), in `%AppData%\MeowKey` on your own computer.

MeowKey reads keyboard and mouse input only to animate the cat. Key contents stay in memory for
the current frame and are never logged, saved or sent anywhere. Nothing about you or your
typing is ever sent anywhere. Settings, stats (numbers only) and saved cats live in `%AppData%\MeowKey`.
A pet photo is read on your computer only to pick colours and markings; the photo itself is not
copied or kept. While roaming, only the positions of windows are read, never their contents.
The microphone and camera are off by default. When you turn them on, sound and pictures stay in
memory for a moment and are never saved or sent; only the features of your voice saying the
cat's name are kept (in `voice.json`), so that it can recognise it.
The only network connection is to GitHub, to look for a new version (once a day, can be turned
off in Settings → General) and to download it when you choose to install it.

## Code signing policy

Release files are built from this repository on GitHub-hosted runners and signed only after a manual approval. Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). See the [code signing policy](CODE_SIGNING.md) for what is signed, who approves it, and the privacy policy.

Every release is also scanned for viruses on the build machine, with Microsoft Defender signatures updated just before the scan (and by about 70 antivirus engines on VirusTotal). A release that is flagged is not published, and the results are listed on each release page.

### Antivirus results for the latest release

<!-- scan-results:start -->
**[MeowKey 1.7.0](https://github.com/millad221/MeowKey/releases/tag/v1.7.0)**

Scanned by Microsoft Defender with signatures 1.463.538.0, updated just before the scan (2026-11-30 09:16 UTC).

| File | Result |
|---|---|
| MeowKey.exe | no threats found |
| MeowKey-Setup.exe | no threats found |
| MeowKey-portable.zip | no threats found |


Also checked by about 70 antivirus engines on VirusTotal:

| File | Result | Report |
|---|---|---|
| MeowKey-Setup.exe | 3 of 65 engines flagged it | [full report](https://www.virustotal.com/gui/file/49a492fbc6816b8b91a830f9f1f0954e0bd59dac1cabd0646b033571f36754b1) |
| MeowKey.exe | 0 of 68 engines flagged it | [full report](https://www.virustotal.com/gui/file/ad80738a7467f8af04e20f32b1aadc087e7eadc189f6cf5584a0a4e040f63848) |
| MeowKey-portable.zip | 0 of 67 engines flagged it | [full report](https://www.virustotal.com/gui/file/df1508b4f14ce3ef4babb4aec99ca29d7b1ad64f07079b700793411415289fcd) |
<!-- scan-results:end -->

## Build from source

Requirements: Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download), and
Visual Studio 2022 (or Build Tools) with the **Desktop development with C++** workload, which
NativeAOT needs for linking. [Inno Setup](https://jrsoftware.org/isinfo.php) is only needed for
the installer.

```powershell
./build.ps1              # run tests and publish dist/MeowKey.exe
./build.ps1 -Installer   # also build dist/MeowKey-Setup.exe
```

During development:

```powershell
dotnet test tests/MeowKey.Core.Tests
dotnet run --project src/MeowKey                  # run the app
dotnet run --project src/MeowKey -- --perf        # show the resource meter
dotnet run --project src/MeowKey -- --snapshot out # render the art to PNG files
```

### Project layout

| Path | Contents |
|---|---|
| `src/MeowKey.Core` | Platform-independent logic: animation springs, behaviour and mood, cat shapes, coats, accessories, keyboard layout, roaming, care and needs, photo analysis, voice and gesture recognition, settings, stats, sounds |
| `src/MeowKey` | Windows app: windows and input, Direct2D/DirectComposition rendering, microphone, camera, updater, tray, settings UI |
| `tests/MeowKey.Core.Tests` | Unit tests for the core |
| `installer` | Inno Setup script |

All artwork is drawn from vector shapes in code. The only bundled assets are two short cat
recordings (a meow and a purr).

## Adding a language

UI text lives in JSON files in [`src/MeowKey/Localization/Languages`](src/MeowKey/Localization/Languages).
English (`en.json`) is the default and is used for any missing text.

1. Copy `en.json` to a new file named after the language code, e.g. `de.json`.
2. Set `"code"`, `"name"` (the language's own name, e.g. `"Deutsch"`) and `"rtl"`
   (`true` for right-to-left scripts such as Arabic or Hebrew).
3. Translate the values in `"strings"`. Keys you leave out fall back to English.

To try it without building, put the file in a `languages` folder next to `MeowKey.exe` or in
`%AppData%\MeowKey\languages` and restart the app; it appears under Settings → General and in
the tray menu. To ship it for everyone, open a pull request adding it to the folder above.

## Contributing

Issues and pull requests are welcome. Please run `dotnet test` before submitting and follow the
existing code style.

## License

[GNU General Public License v3.0](LICENSE)

The meow was recorded by the project's author; the purr recording is public domain. See
[the sound credits](src/MeowKey.Core/Audio/Sounds/CREDITS.md).
