#!/bin/sh
# SPDX-License-Identifier: MPL-2.0
set -eu
cd "$(dirname "$0")/../MGA_PC.KSP"
test "$(grep -l 'new GUIStyle' *.cs)" = MgaTheme.cs
test "$(grep -h 'new MgaTheme(' *.cs | wc -l)" = 1
# Styles borrow stock backgrounds; the harness still owns and destroys its icon and map.
if grep -n 'Texture2D(' MgaTheme.cs; then exit 1; fi
grep -Fq 'Destroy(icon)' FlightHarness.cs
grep -Fq 'Destroy(map)' FlightHarness.cs
grep -Fq 'skin != null && (theme == null || theme.Skin != skin)' FlightHarness.cs
grep -Fq 'finally { GUI.skin = skin;' FlightHarness.cs
if grep -En 'GUI.skin.(button|toggle|box)' *.cs; then exit 1; fi
if sed -n '/void OnGUI()/,/^        }/p' FlightHarness.cs | grep -E 'new (Texture2D|GUIStyle|MgaTheme)|BuildMap\('; then exit 1; fi
for s in Window Main Active Tab Drawer Danger Card Clock Track Input; do
    grep -Fq "theme.$s" ./*.cs
done
echo 'Static style and texture ownership checks passed'
grep -Fq 'SelectedCard=Highlight(' MgaTheme.cs
grep -Fq 'HoverCard=Highlight(' MgaTheme.cs
grep -Fq 'if(!active && GUI.Button(rect,GUIContent.none,GUIStyle.none))' Workbench.cs
