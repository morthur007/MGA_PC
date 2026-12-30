// SPDX-License-Identifier: MPL-2.0
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.GUILayout;
namespace MGA_PC.KSP
{
    // Copies of the stock KSP styles, built once per skin. Backgrounds belong to
    // HighLogic.Skin: nothing here creates, owns or destroys a texture.
    internal sealed class MgaTheme
    {
        internal readonly GUISkin Skin;
        internal readonly GUIStyle Window, Card, SelectedCard, HoverCard, Neutral, Compact, Active, Tab, Danger, Main, Drawer, Input, Track,
            Content, Body, Caption, Prefix, Heading, Accent, Number, Clock, SelectLabel, SelectedLabel, Success, Caution, Alert, Line;
        internal static Color Hex(int rgb) =>
            new Color((rgb >> 16 & 255)/255f, (rgb >> 8 & 255)/255f, (rgb & 255)/255f);
        static void Tint(GUIStyle s,int rgb)
        {
            var c=Hex(rgb);
            s.normal.textColor=s.hover.textColor=s.active.textColor=s.focused.textColor=c;
            s.onNormal.textColor=s.onHover.textColor=s.onActive.textColor=s.onFocused.textColor=c;
        }
        static GUIStyle Text(GUIStyle source,int px)=>new GUIStyle(source)
            {fontSize=px,alignment=TextAnchor.MiddleLeft,wordWrap=true,stretchWidth=true};
        static GUIStyle Action(GUIStyle source)=>new GUIStyle(source)
            {fontSize=12,fixedHeight=29,padding=new RectOffset(6,6,4,4),wordWrap=false,clipping=TextClipping.Clip};
        // A card keeps the box metrics and borrows only a button background, so hover never moves the layout.
        GUIStyle Highlight(Texture2D background)
        {
            var s=new GUIStyle(Card);
            if(background!=null)
            {
                s.normal.background=background;
                s.border=Skin.button.border;
            }
            return s;
        }
        // Label arrays are replaced on a language change, so each is measured once.
        readonly Dictionary<string[],float> widest=new Dictionary<string[],float>();
        internal float Widest(string[] labels)
        {
            if(widest.TryGetValue(labels,out float width)) return width;
            foreach(var label in labels) width=Mathf.Max(width,Tab.CalcSize(new GUIContent(label)).x);
            return widest[labels]=width;
        }
        internal MgaTheme(GUISkin skin)
        {
            Skin=skin;
            // Top padding stays stock: it holds the window title.
            Window=new GUIStyle(skin.window){wordWrap=false,clipping=TextClipping.Clip};
            Window.padding=new RectOffset(12,12,skin.window.padding.top,10);
            // Keeps button bevels off both edges of a scroll viewport.
            Content=new GUIStyle{padding=new RectOffset(2,2,0,0)};
            Body=Text(skin.label,12);
            Caption=Text(skin.label,11);
            Prefix=new GUIStyle(Caption){wordWrap=false,stretchWidth=false};
            Heading=Text(skin.label,14);Heading.fontStyle=FontStyle.Bold;
            Accent=new GUIStyle(Body){fontStyle=FontStyle.Bold};
            Number=new GUIStyle(Heading){fontSize=17};
            Clock=new GUIStyle(Heading){fontSize=26};
            SelectLabel=new GUIStyle(Caption){alignment=TextAnchor.MiddleRight,wordWrap=false};
            SelectedLabel=new GUIStyle(Accent){alignment=TextAnchor.MiddleRight,wordWrap=false};
            Success=new GUIStyle(Body);Tint(Success,0x7ddb6f);
            Card=new GUIStyle(skin.box){padding=new RectOffset(8,8,6,6)};
            Caution=Text(skin.box,12);Caution.padding=new RectOffset(8,8,5,5);Tint(Caution,0xf0bd4f);
            Alert=new GUIStyle(Caution);Tint(Alert,0xff8a80);
            var selected=skin.button.onNormal.background!=null ? skin.button.onNormal.background : skin.button.active.background;
            SelectedCard=Highlight(selected);
            HoverCard=Highlight(skin.button.hover.background);
            Neutral=Action(skin.button);
            Compact=new GUIStyle(Neutral){stretchWidth=false};
            // Toolbar draws the chosen item with the "on" states.
            Tab=new GUIStyle(Neutral);
            Tab.onNormal.background=Tab.onHover.background=Tab.onActive.background=selected;
            Active=new GUIStyle(Neutral){fontStyle=FontStyle.Bold};
            Active.normal.background=selected;
            Danger=new GUIStyle(Neutral);Tint(Danger,0xff8a80);
            Main=Action(skin.button);Main.fontSize=14;Main.fontStyle=FontStyle.Bold;Main.fixedHeight=38;
            Drawer=new GUIStyle(Neutral){alignment=TextAnchor.MiddleLeft};
            Input=new GUIStyle(skin.textField){fontSize=12};
            Track=new GUIStyle(skin.toggle){fontSize=12,richText=true,wordWrap=false};
            Line=new GUIStyle(skin.box){fixedHeight=2,stretchWidth=true,margin=new RectOffset(0,0,4,4),padding=new RectOffset()};
        }
    }

    public sealed partial class FlightHarness
    {
        MgaTheme theme;
        void Label(string s,params GUILayoutOption[] options)=>GUILayout.Label(s,theme.Body,options);
        bool Button(string s,params GUILayoutOption[] options)=>GUILayout.Button(s,theme.Neutral,options);
        bool Narrow(string s,float width)=>GUILayout.Button(s,theme.Compact,MinWidth(width));
        string TextField(string s)=>GUILayout.TextField(s,theme.Input);
        bool Toggle(bool on,string text,params GUILayoutOption[] options)=>GUILayout.Toggle(on,text,theme.Track,options);
        float InnerWidth
        {
            get
            {
                var view=theme.Skin.scrollView;
                var bar=theme.Skin.verticalScrollbar;
                return ThemeGeometry.ScrollContent(window.width,theme.Window.padding.horizontal,
                    view.padding.horizontal+view.margin.horizontal,Mathf.Max(16,bar.fixedWidth)+bar.margin.left);
            }
        }
        int Toolbar(int selectedIndex,string[] labels)
        {
            float room=labels==Counts ? 214 : InnerWidth-theme.Content.padding.horizontal;
            int columns=ThemeGeometry.Columns(theme.Widest(labels),labels.Length,theme.Tab.margin.right,room);
            return SelectionGrid(selectedIndex,labels,columns,theme.Tab,labels==Counts?Width(214):ExpandWidth(true));
        }
        void Rule()=>GUILayout.Label("",theme.Line);
    }
}
