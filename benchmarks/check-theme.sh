#!/bin/sh
# SPDX-License-Identifier: MPL-2.0
set -eu
cd "$(dirname "$0")/../MGA_PC.KSP"
test "$(grep -l 'new GUIStyle' *.cs)" = MgaTheme.cs
test "$(grep -h 'new MgaTheme(' *.cs | wc -l)" = 1
grep -F 'theme?.Dispose();' FlightHarness.cs | grep -q Dispose
grep -Fq 'UnityEngine.Object.Destroy(t)' MgaTheme.cs
grep -Fq 'textures.Clear()' MgaTheme.cs
grep -Fq 'textures.Add(texture)' MgaTheme.cs
if grep -En 'GUILayout.Toggle|GUI.Toggle|GUI.skin.(button|toggle|box)' *.cs; then exit 1; fi
if sed -n '/void OnGUI()/,/^        }/p' FlightHarness.cs | grep -E 'new (Texture2D|GUIStyle|MgaTheme)|BuildMap\('; then exit 1; fi
for s in Chrome Mini Main Active Drawer Danger Card Clock Track Input; do
    grep -Fq "theme.$s" ./*.cs
done
echo 'Static style and texture ownership checks passed'
grep -Fq 'SelectedCard=Plate(Surface(RouteAppearance.SelectedFill,RouteAppearance.SelectedEdge' MgaTheme.cs
grep -Fq 'HoverCard=Plate(Surface(RouteAppearance.HoverFill,RouteAppearance.HoverEdge' MgaTheme.cs
grep -Fq 'if(!active && GUI.Button(rect,GUIContent.none,GUIStyle.none))' Workbench.cs
