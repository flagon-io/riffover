// The macOS music-app monitor (game/src/Bridge/MacMediaBridge.cs runs it: osascript -l JavaScript mac-monitor.js <file>).
// <file>: the bundle ids it may ask, one a line; it rereads it on every read. Each line it prints:
//   {"players": [{id, name, pid}], "states": {id: {state, pos, dur, title, artist, album} or {error}}}
// Before asking each player it prints {"asking": id}: a player that doesn't answer within a few seconds (a hung app)
// gets the monitor restarted without it for a while.
// A player is a regular running app whose scripting dictionary (its .sdef) names a player state, a player position and a
// current track. It never sends an Apple event to an app that isn't running (that would launch it), nor to one it isn't
// allowed to ask (that would show macOS's consent dialog). It spins the run loop between reads so the list of running
// apps stays current, and ends when the game does (its output closes).
ObjC.import('AppKit');
function run(argv) {
  var allowedPath = argv[0];
  var out = $.NSFileHandle.fileHandleWithStandardOutput;
  var scriptable = {};
  var apps = {};
  var players = [];
  for (var tick = 0; ; tick++) {
    if (tick % 5 === 0) players = listPlayers();
    var allowed = readAllowed();
    var states = {};
    for (var i = 0; i < players.length; i++) {
      if (allowed.indexOf(players[i].id) < 0) continue;
      emit({ asking: players[i].id }); // so the game can tell which player stopped answering
      states[players[i].id] = ask(players[i].id);
    }
    emit({ players: players, states: states });
    $.NSRunLoop.currentRunLoop.runUntilDate($.NSDate.dateWithTimeIntervalSinceNow(0.2));
  }

  function emit(value) {
    out.writeData($(JSON.stringify(value) + '\n').dataUsingEncoding($.NSUTF8StringEncoding));
  }

  function listPlayers() {
    var list = [];
    var running = $.NSWorkspace.sharedWorkspace.runningApplications;
    for (var i = 0; i < running.count; i++) {
      try {
        var a = running.objectAtIndex(i);
        if (Number(a.activationPolicy) !== 0) continue; // regular apps (in the Dock) only
        var id = ObjC.unwrap(a.bundleIdentifier);
        var url = a.bundleURL;
        if (!id || url.isNil()) continue;
        var path = ObjC.unwrap(url.path);
        if (!(path in scriptable)) scriptable[path] = isPlayer(path);
        if (scriptable[path]) list.push({ id: id, name: ObjC.unwrap(a.localizedName) || id, pid: a.processIdentifier });
      } catch (e) {}
    }
    return list;
  }

  function isPlayer(path) {
    try {
      var bundle = $.NSBundle.bundleWithPath(path);
      if (bundle.isNil() || bundle.resourcePath.isNil()) return false;
      var res = ObjC.unwrap(bundle.resourcePath);
      var names = [];
      var named = bundle.objectForInfoDictionaryKey('OSAScriptingDefinition');
      if (!named.isNil()) names.push(ObjC.unwrap(named));
      var files = $.NSFileManager.defaultManager.contentsOfDirectoryAtPathError(res, null);
      if (!files.isNil()) {
        for (var i = 0; i < files.count; i++) {
          var f = ObjC.unwrap(files.objectAtIndex(i));
          if (/\.sdef$/i.test(f) && names.indexOf(f) < 0) names.push(f);
        }
      }
      for (var j = 0; j < names.length; j++) {
        var text = $.NSString.stringWithContentsOfFileEncodingError(res + '/' + names[j], $.NSUTF8StringEncoding, null);
        if (text.isNil()) continue;
        var s = ObjC.unwrap(text);
        if (s.indexOf('"player position"') >= 0 && s.indexOf('"player state"') >= 0 && s.indexOf('"current track"') >= 0) return true;
      }
    } catch (e) {}
    return false;
  }

  function readAllowed() {
    var t = $.NSString.stringWithContentsOfFileEncodingError(allowedPath, $.NSUTF8StringEncoding, null);
    if (t.isNil()) return [];
    return ObjC.unwrap(t).split('\n').filter(function (x) { return x.length > 0; });
  }

  function ask(id) {
    try {
      var app = apps[id] || (apps[id] = Application(id));
      if (!app.running()) return { error: 'not running (-600)' };
      var s = { state: String(app.playerState()), pos: 0, dur: 0, title: '', artist: '', album: '' };
      try { s.pos = Number(app.playerPosition()) || 0; } catch (e) {}
      try {
        var t = app.currentTrack;
        s.title = String(t.name() || '');
        s.artist = String(t.artist() || '');
        s.album = String(t.album() || '');
        s.dur = Number(t.duration()) || 0;
      } catch (e) {}
      return s;
    } catch (e) {
      return { error: String(e) };
    }
  }
}
