# Accessibility

We want everyone who loves music to be able to play Riffover, and to use its website and docs. This page says plainly what works today, what doesn't yet, and how to tell us what's in your way.

Riffover is pre-alpha, so this list will change a lot. If something here is wrong, or something you need is missing, please [open an issue](https://github.com/flagon-io/riffover/issues/new/choose) with the **accessibility** label. Reports from players who use assistive technology shape what we build next.

## The game

### What helps today

- **Play with what you have.** Guitar controllers, a keyboard, or any game controller you bind in the ten-second binding wizard. On a keyboard, guitar is A S D F G and drums are D F J K and Space.
- **Tap mode on the keyboard.** KEYBOARD PLAY can be set to tap mode, so a fret press alone plays the note, with no separate strum.
- **Menus work with a controller alone.** Everything in the menus can be reached with a guitar's frets and strum, or a gamepad. No typing is needed to find and play songs: EXPLORE browses without a keyboard, and GET CHART finds charts for what's already playing.
- **NO FAIL.** Turn it on in Settings → GAMEPLAY to play every song to the end, however many notes you miss. Easy is forgiving even without it.
- **LEARN TO PLAY.** Short lessons on your own controller, one idea at a time, with a picture of what to press. Nothing in it can be failed, and each lesson waits until you choose START.
- **Your own highway.** Settings → NOTES & HIGHWAY (and MY HIGHWAY on the pause menu) has NOTE SPEED, LEFT-HANDED, NOTE COLORS and NOTE SHAPES. Each player on the PC has their own. The two color sets for color-blind players (RED-GREEN and BLUE-YELLOW) keep every pair of lanes at least twice as far apart as the standard colors do, measured with a simulation of each kind of color blindness; we'd like to hear from color-blind players how they do in practice. With shapes on, green is a circle, red a square, yellow a triangle, blue a diamond and orange a bar, on the notes and on the frets.
- **LESS FLASHING and LESS MOTION.** In Settings → DISPLAY. The first turns down hit flashes, the stage lights' pulses and Surge's lightning; the second holds the camera still and slows the lights that sweep the stage.
- **Meters beside the notes, not only in color.** The crowd and Surge meters are on the highway's edges by the strike line: how many segments are lit and how high carries the level, a notch marks the line that matters (Surge's half-way, the crowd's danger line), and each meter has an icon. Their pulses are slow and soft, never a strobe.
- **AUTO SURGE.** For players who can't tilt the guitar or reach Select, Settings → GAMEPLAY → AUTO SURGE turns Surge on by itself once it's ready, at a busy part of the song. Off by default.
- **Fewer flashing effects on the highway.** Surge's lightning flickers softly (never more than 2.5 dips a second, and never dark), and Settings → DISPLAY → GRAPHICS → HIGHWAY EFFECTS OFF turns its lightning, flicker and activation flash off, leaving a steady glow.
- **TIMING WINDOW.** A more forgiving timing window in Settings → GAMEPLAY gives you more time to hit each note.
- **HIT FEEL.** Below it, for slower or less steady hands: up to 150 ms either way on every difficulty, more time for your frets to land after a strum, sustains that forgive a slipping finger, and a guard against accidental double strums. Scores with it are kept on your PC.
- **Timing calibration.** Settings → CALIBRATION → CALIBRATE measures your setup (strum to clicks, then to a gem with the sound off). Each part waits on its instructions until you choose START, gives you four beats to settle in, and can be stopped or tried again. FIX MY TIMING, AUDIO OFFSET and VIDEO OFFSET line the notes up with what you hear and see, including over Bluetooth headphones.
- **MISS SOUNDS** can be turned off. Crowd volume has its own setting.
- **Difficulties for every part.** Easy through Expert.
- **Your music, your volume.** Songs play from your own music app, so your system's audio settings, mono audio and volume tools all still apply.

### What's missing (and planned)

- A UI scale and text size setting, and a high-contrast highway.
- Menus that read out with a screen reader.
- Remappable keyboard keys.
- A full contrast audit of the website's text against its dark backgrounds.

## The website and docs

We aim for [WCAG 2.2](https://www.w3.org/TR/WCAG22/) level AA across riffover.com.

- Every page works with a keyboard, with a visible focus outline and a skip-to-content link.
- Pages are built from real headings, landmarks and labels, so screen readers can navigate them.
- Animation, including the 3D stage, respects your system's reduced-motion setting.
- Loading states are announced to screen readers and keep the page from jumping around.

If you find a page that doesn't work with your setup, please tell us: the page, your browser and assistive technology, and what happened.

## Making changes

If you contribute (see [CONTRIBUTING.md](CONTRIBUTING.md)), please keep it this way:

- **Website:** test with the keyboard, and check new pages with an accessibility checker such as Lighthouse or axe. Use real buttons and links, label every control, and respect `prefers-reduced-motion`.
- **Game:** every new screen must work with a guitar or gamepad alone, and never require typing. Don't use color as the only way to tell things apart.

