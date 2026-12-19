# Atlas-workspaces

Named desktop layouts for a multi-monitor Windows rig, fired from a Stream Deck
key (or a shortcut): one press opens, closes and places every window on its
screen.

Built for a four-screen setup with an Elgato Stream Deck, but the idea is
general: `registry.json` says what a workspace is (which app on which screen,
where), `ws.ps1` makes it so.

## Contents

| File | What it is |
|---|---|
| `registry.json` | Screens (x, y, w, h) and workspaces (`00` Empty, `01` Home, ...; slot per screen) |
| `ws.ps1` | `-Action open -Id 01` opens/places a workspace; `-Id 00` closes everything; `-DryRun`, `-SkipHermes` for testing |
| `ui.ps1` | Extra keys: snap-left/right/max, media prev/play/next |
| `close-brave.ps1` | Helper that answers Brave's "Close all tabs?" dialog |
| `TaskBarToggle.cs` | `TaskBarToggle.exe`: toggles "show taskbar on all displays" (HKCU ...\Explorer\Advanced\MMTaskbarEnabled), restarts Explorer and the screen-number overlay to apply it |
| `home.png`, `home@2x.png`, `icons/` | Key art for the Stream Deck buttons |

## Deploy

Copy the folder to `C:\Users\Admin\workspaces\` on the target machine (paths in
`ws.ps1` are absolute) and reboot or run the script by hand. On the machine
these were written for:

- Screens: S1 -690,-1050 1680x1002; S2 990,-1050 1680x1002; S3 0,0 1920x1032;
  S4 1920,0 1920x1032 (Heights are the working area, taskbar excluded.)
- `ws.ps1` launches Brave, Hermes, WhatsApp and Voxaris and places them with
  `cua-driver call set_window_frame` (the script expects the cua-driver exe at
  `C:\Users\Admin\AppData\Local\Programs\Cua\cua-driver\bin\cua-driver.exe`).
- Stream Deck keys are Elgato `Open` actions pointing at `Home.lnk` / `Empty.lnk`
  which run `powershell.exe -WindowStyle Hidden -File ws.ps1 -Action open -Id NN`.

Everything machine-specific (paths, screen rectangles, app exe names) is at the
top of `ws.ps1` and in `registry.json`; edit those for your own rig.

## Licence

MIT
