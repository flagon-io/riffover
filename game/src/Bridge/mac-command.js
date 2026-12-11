// One command to one macOS player (game/src/Bridge/MacMediaBridge.cs): osascript -l JavaScript mac-command.js <bundle id> <verb> [seconds].
// Verbs: play, pause, next, previous, seek (to the seconds given).
function run(argv) {
  var app = Application(argv[0]);
  if (!app.running()) throw new Error('not running (-600)');
  switch (argv[1]) {
    case 'play': app.play(); break;
    case 'pause': app.pause(); break;
    case 'next': app.nextTrack(); break;
    case 'previous': app.previousTrack(); break;
    case 'seek': app.playerPosition = parseFloat(argv[2]); break;
    default: throw new Error('unknown command ' + argv[1]);
  }
  return '';
}
