# Writes game/THIRD_PARTY_NOTICES.txt from the running engine (plus the crowd sounds' credits from
# game/assets/audio/CREDITS.txt): Godot's MIT license, every
# bundled component with its copyright and license, and the license texts. Rerun after
# upgrading Godot (from the repo root):
#   Godot_v4.x_console.exe --headless --script tools/notices/godot-notices.gd -- game/THIRD_PARTY_NOTICES.txt
extends SceneTree

func _init():
	var out := "Third-party notices for Riffover\n\nRiffover is built with the Godot Engine (https://godotengine.org), used under the MIT License, and the components it bundles, each under the license named below.\n\n"
	# The crowd sounds' credits (CC BY needs attribution wherever the game goes).
	var sounds := FileAccess.open("game/assets/audio/CREDITS.txt", FileAccess.READ)
	if sounds != null:
		out += "================================================================
" + sounds.get_as_text().strip_edges() + "

"
	out += "================================================================\nGodot Engine\n================================================================\n\n" + Engine.get_license_text() + "\n\n"
	var lic := Engine.get_license_info()
	for c in Engine.get_copyright_info():
		out += "================================================================\n" + str(c["name"]) + "\n================================================================\n"
		for p in c["parts"]:
				pass
			for line in p["copyright"]:
				out += "Copyright " + str(line) + "\n"
			out += "License: " + str(p["license"]) + "\n\n"
	out += "################################################################\nLicense texts\n################################################################\n\n"
	var keys := lic.keys()
	keys.sort()
	for k in keys:
		out += "---------------- " + str(k) + " ----------------\n\n" + str(lic[k]) + "\n\n"
	var f := FileAccess.open(OS.get_cmdline_user_args()[0], FileAccess.WRITE)
	f.store_string(out)
	f.close()
	quit()
