# Testing QuantumStoragePacks in RimWorld

This document describes how to build this mod, launch RimWorld with an isolated
test profile, and **actually view the game window**. It also covers the headless
workflow used for log-only smoke tests.

The short version:

```bash
bash build.sh 1
DISPLAY=:0 /rimworld/1.2/RimWorldLinux \
  -savedatafolder=/tmp/opencode/rw-test \
  -logfile /tmp/opencode/rw-test/Player.log
```

Do **not** add `-batchmode` or `-nographics`, and do **not** launch under `Xvfb`
if you want an interactive window.

---

## 1. Prerequisites

You need:

- a built mod in the game's `Mods` directory;
- an X display you can see;
- a separate save-data folder so testing does not touch a real colony;
- optionally, `xdpyinfo`, `xwininfo`, and ImageMagick's `import` for verifying
  what is on screen.

Check the current display:

```bash
echo "$DISPLAY"
xdpyinfo >/dev/null && echo "display is usable"
```

In this sandbox, `DISPLAY=:0` is a real X display. Launching with that display
shows the game window on the desktop. `Xvfb` is only a virtual framebuffer and
does not create a window you can interact with by itself.

If `xdpyinfo` fails, use X11 forwarding or a VNC server; see section 5.

---

## 2. Build and install this mod

Run from the repository root:

```bash
bash build.sh 1
```

`build.sh`:

- restores NuGet packages;
- builds the `Release v1.2` through `Release v1.6` configurations;
- builds `Release v1.7`;
- copies the assembled mod into `/rimworld/1.2/Mods/QuantumStoragePacks`;
- copies that folder into the other supported RimWorld installs.

The `1` argument makes the script build once and exit instead of watching for
changes.

The output layout is:

```text
/rimworld/<version>/Mods/QuantumStoragePacks/
  About/About.xml
  Defs/
  Languages/
  Textures/
  1.2/Assemblies/QuantumStoragePacks.dll
  1.3/Assemblies/QuantumStoragePacks.dll
  ...
```

Do not move the assemblies to `Assemblies/` at the mod root. RimWorld selects
the versioned folder.

---

## 3. Create an isolated test profile

Use a throwaway save-data folder under `/tmp/opencode`:

```bash
rm -rf /tmp/opencode/rw-test
mkdir -p /tmp/opencode/rw-test/Config
```

Create `/tmp/opencode/rw-test/Config/ModsConfig.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ModsConfigData>
  <version>1.2.3005 rev1194</version>
  <activeMods>
    <li>brrainz.harmony</li>
    <li>ludeon.rimworld</li>
    <li>hopeseekr.betterrimworlds.quantumstoragepacks</li>
  </activeMods>
  <knownExpansions />
</ModsConfigData>
```

Notes:

- The package ID must match `About/About.xml`. This mod uses
  `HopeSeekr.BetterRimworlds.QuantumStoragePacks`; the active-mod ID is
  case-insensitive.
- RimWorld may rewrite this file on startup, especially if expansions or
  installed mods are detected. That is normal.
- If you are testing another build, adjust `<version>` or simply delete the file
  and enable the mod through the in-game **Options → Mods** screen.
- Using a separate `-savedatafolder` means test saves, config, and logs cannot
  damage a real colony.

---

## 4. Launch a visible game window

Use the actual X display. On this machine that is `:0`:

```bash
DISPLAY=:0 /rimworld/1.2/RimWorldLinux \
  -savedatafolder=/tmp/opencode/rw-test \
  -logfile /tmp/opencode/rw-test/Player.log
```

Other versions use the same pattern:

```bash
DISPLAY=:0 /rimworld/1.3/RimWorldLinux -savedatafolder=/tmp/opencode/rw-test -logfile /tmp/opencode/rw-test/Player.log
DISPLAY=:0 /rimworld/1.4/RimWorldLinux -savedatafolder=/tmp/opencode/rw-test -logfile /tmp/opencode/rw-test/Player.log
DISPLAY=:0 /rimworld/1.5/RimWorldLinux -savedatafolder=/tmp/opencode/rw-test -logfile /tmp/opencode/rw-test/Player.log
DISPLAY=:0 /rimworld/1.6/RimWorldLinux -savedatafolder=/tmp/opencode/rw-test -logfile /tmp/opencode/rw-test/Player.log
DISPLAY=:0 /rimworld/1.7-steam/rimworld -savedatafolder=/tmp/opencode/rw-test -logfile /tmp/opencode/rw-test/Player.log
```

The game window should appear on the desktop. If `DISPLAY` is already set
correctly, the `DISPLAY=:0` prefix is optional.

To verify the window exists from another terminal:

```bash
DISPLAY=:0 xwininfo -root -tree | grep -i rimworld
```

To capture the current screen:

```bash
DISPLAY=:0 import -window root /tmp/opencode/rw-test/screenshot.png
```

To keep the game running in the background while you inspect logs:

```bash
DISPLAY=:0 /rimworld/1.2/RimWorldLinux \
  -savedatafolder=/tmp/opencode/rw-test \
  -logfile /tmp/opencode/rw-test/Player.log \
  >/tmp/opencode/rw-test/stdout.log 2>&1 &

echo $! > /tmp/opencode/rw-test/game.pid
```

Stop it later with:

```bash
kill "$(cat /tmp/opencode/rw-test/game.pid)"
```

---

## 5. Headless or remote viewing

### 5.1 X11 forwarding

If you connect with SSH, use X11 forwarding:

```bash
ssh -X user@host
```

Then run the game normally. The window is forwarded to your local X server. This
is usually the simplest remote interactive option.

### 5.2 Virtual display plus VNC

If the machine truly has no visible X display, start a virtual display:

```bash
Xvfb :99 -screen 0 1280x720x24 >/tmp/opencode/xvfb.log 2>&1 &
echo $! > /tmp/opencode/xvfb.pid
```

Run the game against it:

```bash
DISPLAY=:99 /rimworld/1.2/RimWorldLinux \
  -savedatafolder=/tmp/opencode/rw-test \
  -logfile /tmp/opencode/rw-test/Player.log
```

This instance is not directly visible. To see it, either capture screenshots:

```bash
DISPLAY=:99 import -window root /tmp/opencode/rw-test/screenshot.png
```

or expose it over VNC if `x11vnc` is installed:

```bash
x11vnc -display :99 -forever -shared -rfbport 5900
```

Then connect a VNC client to port `5900`.

If `x11vnc` is not installed, install it with your package manager or use X11
forwarding instead.

### 5.3 Record a headless session

For a short recording of a virtual display:

```bash
ffmpeg -y -f x11grab -video_size 1280x720 -framerate 15 \
  -i :99 -t 60 /tmp/opencode/rw-test/recording.mp4
```

Stop `Xvfb` when finished:

```bash
kill "$(cat /tmp/opencode/xvfb.pid)"
```

---

## 6. Create a minimal test mod from scratch

Use a temporary directory outside this repository. Do not change the repository
layout for experiments.

```bash
mkdir -p /tmp/opencode/TestMod/About
mkdir -p /tmp/opencode/TestMod/Defs/ThingDefs
```

Create `/tmp/opencode/TestMod/About/About.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ModMetaData>
  <name>Local Test Mod</name>
  <author>Local Tester</author>
  <packageId>local.testmod</packageId>
  <supportedVersions>
    <li>1.2</li>
  </supportedVersions>
  <description>A throwaway mod for testing definitions and patches.</description>
</ModMetaData>
```

Create `/tmp/opencode/TestMod/Defs/ThingDefs/TestItem.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Defs>
  <ThingDef ParentName="ResourceBase">
    <defName>LocalTestItem</defName>
    <label>local test item</label>
    <description>A harmless item used to verify that a local test mod loads.</description>
    <graphicData>
      <texPath>Things/Item/Resource/Steel</texPath>
      <graphicClass>Graphic_Single</graphicClass>
    </graphicData>
    <stackLimit>75</stackLimit>
    <thingCategories>
      <li>ResourcesRaw</li>
    </thingCategories>
    <statBases>
      <Mass>1</Mass>
      <MarketValue>1</MarketValue>
    </statBases>
  </ThingDef>
</Defs>
```

Install it into a specific RimWorld version:

```bash
rm -rf /rimworld/1.2/Mods/TestMod
cp -a /tmp/opencode/TestMod /rimworld/1.2/Mods/TestMod
```

Add `local.testmod` to the test profile's `activeMods`, then launch the game as
described above:

```xml
<li>local.testmod</li>
```

In game, use developer mode and the spawn tool, or a debug action, to confirm
that `LocalTestItem` exists when needed.

### C# test mods

For a C# test mod, follow the same conventions as this repository:

- target `.NET Framework 4.8` (`net48`) for 1.2–1.6;
- use the RimWorld version's `Assembly-CSharp.dll`, `UnityEngine*.dll`, and
  Harmony references;
- put the assembly in `<mod>/<version>/Assemblies/YourMod.dll`;
- keep the assembly name and `packageId` consistent;
- apply Harmony patches **per type** in its own `try/catch`, not one
  `harmony.PatchAll(Assembly)` call when any target is version-sensitive.

The existing `Source/QuantumStoragePacks.csproj` and `QuantumStoragePacks.cs`
are working examples of the versioned build and patch-loading pattern.

---

## 7. Check the log

The log is the first place to look when a test mod does not appear or a patch
fails.

```bash
tail -n 200 /tmp/opencode/rw-test/Player.log
```

Look for:

```bash
grep -iE "xml error|exception|harmony|failed|quantum" \
  /tmp/opencode/rw-test/Player.log
```

Useful signals:

- `XML error` means a definition field or value is invalid.
- `Could not load` or `def ... is not found` means a def name is wrong.
- `Harmony patch failed` means a `TargetMethod` or patch signature is wrong.
- `Mod ... did not load any content` means the mod folder layout or content
  folders are wrong.
- A clean startup does not prove gameplay works; it only proves definitions and
  Harmony patches loaded.

---

## 8. Suggested test checklist for this mod

Use a disposable colony in the isolated profile.

| Area | Checks |
| --- | --- |
| Crafting | The Fabrication Bench recipe produces `QuantumStoragePackItem`; existing queued `Make_QuantumStoragePack` bills still resolve. |
| Pad | Build and power a 1×1 charging pad. Confirm it has no Storage tab and a hauler delivers an undercharged pack ahead of ordinary storage hauling. Offer two undercharged packs and confirm only one is delivered at a time. |
| Auto-charge threshold | Give a loaded pack more than three days of charge relative to its stored mass (e.g. above 300 W at 500 kg, or above 150 W at 250 kg) and confirm haulers leave it alone; lower it to three days or less and confirm it is hauled to the pad. Confirm an empty pack below full charge is still hauled. |
| Charging | Confirm ordinary hauling leaves the pack on the pad while it charges. Verify power loss pauses charging, reconnection resumes it, and full charge drops the pack onto nearby floor for pickup and frees the pad for the next pack. |
| Cargo | Set filters and priority, haul cargo into a charged pack, verify partial stacks and the 500 kg / 5,000 unit limits. |
| Cargo stockpiles | Create both pack stockpiles under Architect → Zone. Start with an empty 0% pack in **Quantum Packs With Room** and verify it gets charged and returned. Fill it until another unit of cargo cannot fit, verify it moves to **Full Quantum Packs**, then empty it and verify it moves back. |
| Mobility | Pick up and drop a loaded pack; use **Move Pack**; haul it to and from a pad. |
| UI | Storage tab, contents tab, copy/paste settings, Empty Pack, cargo-aware label, charge inspect text. |
| Saving | Save and load with a pack on the ground, on a pad, in a pawn inventory, and in a caravan. |
| Decay | Confirm off-grid charge drains proportionally to stored mass (5 days at 500 kg, 10 days at 250 kg), catches up after being held off-map, and immediately dumps all contents when charge hits 0.0. |
| Ejection | Destroy a pack, empty a pack with no floor space, and test ejection in a caravan. |
| Migration | Load a save containing an installed legacy pack, a minified legacy pack, and a held legacy pack. Confirm cargo, charge, filters, HP, and pad placement. |
| Versions | Repeat startup and the basic haul/charge/load flow on each supported RimWorld version. |

---

## 9. Troubleshooting

### The game starts but I cannot see it

You are probably running it under `Xvfb` or with an invalid `DISPLAY`. Check:

```bash
echo "$DISPLAY"
xdpyinfo
DISPLAY=:0 xwininfo -root -tree | grep -i rimworld
```

Use a real display, X11 forwarding, or VNC as described above.

### The window appears on the wrong desktop

Set `DISPLAY` explicitly to the display belonging to the desktop session where
you want the window:

```bash
DISPLAY=:0 /rimworld/1.2/RimWorldLinux ...
```

### The mod is not active

Check the package ID in `About/About.xml` and in the test profile's
`ModsConfig.xml`. Then check the log for:

```text
Mod ... is missing packageId
Mod ... did not load any content
```

### The game rewrites ModsConfig.xml

That is expected. RimWorld normalizes active mods and detected expansions.
After the first launch, confirm the mod through the in-game **Options → Mods**
screen if necessary.

### A build succeeded but the game still runs old code

`build.sh` copies assemblies into the versioned folders. Confirm the timestamp:

```bash
ls -l /rimworld/1.2/Mods/QuantumStoragePacks/1.2/Assemblies/
```

If you build only a single configuration with `dotnet build`, remember that the
assembly lands in the output path selected by that configuration. The full
`build.sh` is the safe option.

### Clean up

```bash
kill "$(cat /tmp/opencode/rw-test/game.pid)" 2>/dev/null || true
kill "$(cat /tmp/opencode/xvfb.pid)" 2>/dev/null || true
rm -rf /tmp/opencode/rw-test /tmp/opencode/TestMod
```

Do not delete the game's real config folder or a real colony save.
