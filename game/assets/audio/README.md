# Crowd and count-in audio

Real recordings here replace the procedural placeholders (`game/src/Audio/Synth.cs`)
automatically: drop a file in with one of these names, run the game, done. Each can be `.ogg` or
`.wav` (`.ogg` wins if both exist). Numbered variants (`cheer_2.ogg` ... `cheer_9.ogg`, and the same
for `roar`, `groan` and `applause`) are picked at random, never the same one twice running. The log
line `[crowd] sounds:` lists what loaded (bracketed names are still placeholders).

| File | Used for | Now |
| --- | --- | --- |
| `murmur` | Looping crowd murmur before songs (cut to loop seamlessly; the game loops Ogg files itself) | Recording |
| `roar` | Surge, a perfect solo, a big finish, a good result; under big cheers | Recording |
| `cheer` | Streak milestones and solos, louder for bigger moments | Recordings (`cheer`, `cheer_2`) |
| `applause` | The end of a set, as big as the performance | Recording |
| `groan` | Losing a 15+ streak, failing, a rough set | Placeholder |
| `click` | Count-in stick click | Placeholder |
| `click_accent` | First (accented) click of the count-in | Placeholder |
| `miss` | Miss or overstrum clunk (Settings → Miss sounds) | Placeholder |

Only CC0 or CC BY sounds (never NC, ND or "royalty free" without a clear license). Record each one
in [CREDITS.txt](CREDITS.txt) (source page, author, license, the date you checked it, what you cut)
and in [ASSETS.md](../../../ASSETS.md). Keep them small: Ogg Vorbis, trimmed, mono where stereo adds
nothing.
