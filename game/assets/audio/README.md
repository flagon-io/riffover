# Crowd and count-in audio

Drop real sounds here and they replace the procedural placeholders (`game/src/Audio/Synth.cs`) automatically. Each can be `.ogg` or `.wav` (`.ogg` wins if both exist):

| File | Used for |
| --- | --- |
| `murmur` | Looping crowd murmur during the intro (set loop on import) |
| `roar` | Big crowd swell before the count-in, and on a good result |
| `cheer` | Streak milestones (every 25 notes) |
| `groan` | Losing a 15+ streak, or a rough set |
| `click` | Count-in stick click |
| `click_accent` | First (accented) click of the count-in |
| `miss` | Miss or overstrum clunk (Settings → Miss sounds) |

Only use sounds you have the rights to (CC0 packs are a safe bet), and list each one in [ASSETS.md](../../../ASSETS.md).
