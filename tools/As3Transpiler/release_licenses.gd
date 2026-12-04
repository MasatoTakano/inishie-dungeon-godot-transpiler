extends SceneTree

# 配布物の licenses/ に入れる Godot のライセンスの表記を、Godot のエディターが持つ文から書く（release.py が
# `godot --headless --script release_licenses.gd -- <書く場所>` で動かす。ネットから取らない）。
#   Godot-LICENSE.txt    Godot Engine 本体（Engine.get_license_text）
#   Godot-COPYRIGHT.txt  Godot が含む物の著作権（Engine.get_copyright_info）と、そのライセンスの全文（Engine.get_license_info）
func _init() -> void:
	var directory := OS.get_cmdline_user_args()[0]
	_write(directory.path_join("Godot-LICENSE.txt"), Engine.get_license_text())
	var text := ""
	for component in Engine.get_copyright_info():
		text += "Comment: %s\n" % component["name"]
		for part in component["parts"]:
			text += "Files: %s\n" % ", ".join(part["files"])
			for line in part["copyright"]:
				text += "Copyright: %s\n" % line
			text += "License: %s\n" % part["license"]
		text += "\n"
	var licenses := Engine.get_license_info()
	for license in licenses:
		text += "License: %s\n%s\n\n" % [license, licenses[license]]
	_write(directory.path_join("Godot-COPYRIGHT.txt"), text)
	quit()


func _write(path: String, text: String) -> void:
	var file := FileAccess.open(path, FileAccess.WRITE)
	file.store_string(text)
