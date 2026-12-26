---
title: Graphics and requirements
description: "What Riffover needs to run, the GRAPHICS presets and settings, and what we've measured on real hardware."
section: Guides
order: 4
---

# Graphics and requirements

## What you need

- **Windows 10 or 11, macOS 11 or later (Apple silicon or Intel), or Linux (x86_64).**
- **A graphics chip with Vulkan or Direct3D 12 support** (on macOS, Godot draws through Metal, or Vulkan via MoltenVK). Riffover's stage is built to run on the graphics built into ordinary laptops, not only on gaming cards. On Linux, install your distro's Vulkan driver (Mesa covers Intel and AMD).
- **A keyboard or a guitar controller.** To chart and play along with your own music, music playing in an app Riffover can follow (see the [FAQ](https://www.riffover.com/faq)); songs with their own audio play right away.

The numbers below were measured on Windows; macOS and Linux haven't been measured yet.

### What we've measured

The 3D stage's GPU time per frame, with a song playing, at a 1920x1080 window. A 60 fps frame has 16.7 ms.

| Graphics chip | Preset | Render scale | GPU time (median) | Holds 60 fps? |
| --- | --- | --- | --- | --- |
| Intel UHD-class integrated graphics (13th-gen laptop chip) | LOW | 50% | 2.0 ms | Yes |
| | LOW | 67% (LOW's default) | 2.8 ms | Yes |
| | LOW | 100% | 4.7 ms | Yes |
| | MEDIUM | 100% | 7.2 ms | Yes |
| | HIGH | 100% | 10.3 ms | Yes |
| NVIDIA RTX 4090 | LOW / MEDIUM / HIGH | 100% | 0.1 / 0.2 / 0.2 ms | Yes, with room to spare |

Surge on adds about 1 ms on HIGH on the integrated graphics above (10.3 → 11.2 ms). The whole game, not only the stage, ran at about 175 fps on LOW, 98 on MEDIUM and 75 on HIGH there with sync off.

The game uses Godot's Mobile renderer. The desktop one (Forward+) drew the same picture for two to three times the GPU time on that chip. Older and smaller chips than this one have less room, so AUTO may pick LOW on them.

We haven't measured other chips yet. If you play on something that isn't here, the numbers are easy to get (see [Measuring](#measuring)) and we'd love to add them.

## Gameplay never depends on the frame rate

Riffover reads your controller 240 times a second while a song plays, whatever the frame rate, and stamps each press when it's read. The judge and the song clock run on audio time, not on frames. So capping the frame rate at 30 or running on a slow GPU makes the picture less smooth, but your timing is judged exactly the same. At a 30 fps cap we measured input read every 4.2 ms (median, 4.5 ms at the 99th percentile) while 30 frames a second were drawn.

## Presets

**Settings → DISPLAY → GRAPHICS** has four presets for how much the stage draws. The screen itself (mode, monitor, sync and frame rate) is on the page above it, **Settings → DISPLAY**, and presets never change it. Change any setting and the preset shows CUSTOM. Settings apply as you change them and are saved.

- **AUTO** (the default) measures your PC while the stage plays and picks LOW, MEDIUM or HIGH. If songs run slow for a while it steps down, between songs, never in the middle of one.
- **LOW**: the stage at 67% scale, about 60 people in the crowd, no outlines, beams, glow or LED wall detail, and lighter highway effects. The band still plays and the crowd still bounces on the beat.
- **MEDIUM**: full scale, about 120 people with outlines, beams and glow, FXAA.
- **HIGH**: full scale, about 200 people, the LED wall's full detail, 4x MSAA.

## Settings

| Setting | What it does |
| --- | --- |
| Render scale | How much of the window's resolution the 3D stage renders at (50% to 100%). The menus and HUD stay sharp. |
| Anti-aliasing | Off, FXAA, MSAA 2x or MSAA 4x. |
| Crowd | LOW (about 60 people), MEDIUM (about 120) or HIGH (about 200). |
| Crowd outlines | The ink outlines around the crowd and the band. |
| Light beams | The sweeping beams and the band's spotlights. |
| LED walls | Detailed (beat rings and sparkle) or simple screens behind the stage. |
| Glow | Bloom around lights, notes and flames. |
| Haze | The stage haze the lights shine through. |
| Highway effects | Full, reduced or off: sparks when you hit notes, dust drifting in the lights, and Surge's lightning. Reduced (LOW) draws Surge lighter (no depth under the board, plainer fire, bolts without forks); off keeps Surge to a steady glow with no lightning, flicker or flash. |
| Crowd reacts | How the crowd shows you're playing well: from the front, all together, or big moments only. A matter of taste, not speed. |

## Display

**Settings → DISPLAY**:

| Setting | What it does |
| --- | --- |
| Screen mode | FULLSCREEN, BORDERLESS or WINDOWED. Fullscreen has the least delay and is the pick for a TV. Borderless fills the screen too, and switching to other apps is instant. `F11` switches between a window and the full mode you used last. |
| Monitor | Which monitor or TV the game opens on. Shown when there's more than one. If it's unplugged, the game opens where your system puts it. |
| Window size | The window's size when windowed. |
| Frame rate cap | 30, 60, 120, 144 or unlimited. |
| Sync | OFF draws as fast as it can (or at the cap), with some tearing. VSYNC waits for your screen: no tearing. VARIABLE REFRESH is for G-SYNC and FreeSync screens: each frame shows the moment it's drawn and the frame rate is held just under the refresh rate (144 Hz → 138 FPS, 240 → 224), so there's no tearing and no wait. Turn variable refresh on in your graphics driver too; it works best in fullscreen. |

## Measuring

The numbers above come from the game's own measuring mode, run from the `game/` folder of a checkout:

```sh
godot --path . -- --shot=playing --out=shot.png --size=1920x1080 --measure=300 --graphics=low --scale=67
```

It plays the stage for 300 frames and prints the GPU's name, the window size, the median and 95th-percentile GPU time, the number of people, draw calls and triangles. Add `--gpu-index 1` before `--path` to pick another GPU on a laptop with two.
