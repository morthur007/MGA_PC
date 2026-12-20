// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.GUILayout;
namespace MGA_PC.KSP
{
    internal sealed class MgaTheme : IDisposable
    {
        internal readonly GUIStyle SelectLabel, SelectedLabel, Chrome, Mini, Card, SelectedCard, HoverCard, Accent, Input, Neutral, Active, Danger, Main, Disabled, Body, Caption, Heading,
            Number, Clock, Title, Track, Line, Alert, Success, Caution, Drawer;
        internal readonly Texture2D On, Off;
        readonly List<Texture2D> textures = new List<Texture2D>();
        public readonly Font Typeface;
        internal static Color Hex(int rgb, float alpha = 1) =>
            new Color((rgb >> 16 & 255)/255f, (rgb >> 8 & 255)/255f, (rgb & 255)/255f, alpha);
        // Rasterize four subpixels per texel. The halo lies outside the layout rect.
        Texture2D Surface(int fill, int edge, int radius, float opacity=1, int bottom=0,
            int halo=0, int width=40, int height=40, int knob=0)
        {
            int w=width+halo*2, h=height+halo*2;
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,false)
                {wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};
            textures.Add(texture);
            var pixels=new Color[w*h];
            for(int j=0;j<h;j++)
            for(int i=0;i<w;i++)
            {
                Color sum=Color.clear;
                for(int k=0;k<4;k++)
                {
                    float x=i-halo+.25f+(k%2)*.5f, y=j-halo+.25f+(k/2)*.5f;
                    double dist=ThemeGeometry.Distance(x,y,width,height,radius);
                    Color c;
                    if(dist>0) c=Hex(0x42B7DC,halo==0 ? 0 : .26f*(float)Math.Exp(-dist*dist/12));
                    else if(knob!=0)
                    {
                        float dx=x-(knob==1?25:9), dy=y-9;
                        c=Hex(dx*dx+dy*dy<49 ? (knob==1?0xffffff:0xd8e2e8) : fill);
                    }
                    else if(dist> -1) c=Hex(edge);
                    else if(bottom==0) c=Hex(fill,opacity);
                    else
                    {
                        c=Color.Lerp(Hex(bottom),Hex(fill),y/height);
                        if(y>height-2) c=Color.Lerp(c,Color.white,.2f);
                    }
                    sum+=new Color(c.r*c.a,c.g*c.a,c.b*c.a,c.a);
                }
                if(sum.a>0) pixels[j*w+i]=new Color(sum.r/sum.a,sum.g/sum.a,sum.b/sum.a,sum.a/4);
            }
            texture.SetPixels(pixels);
            texture.Apply(false,true);
            return texture;
        }
        static RectOffset Pad(int x,int y)=>new RectOffset(x,x,y,y);
        GUIStyle Text(int px,int color,bool bold=false)
        {
            var s=new GUIStyle{font=Typeface,fontSize=px,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,
                alignment=TextAnchor.MiddleLeft,stretchWidth=true,wordWrap=true,margin=Pad(0,2)};
            Paint(s,null,color);
            return s;
        }
        static void Paint(GUIStyle s,Texture2D bg,int color)
        {
            foreach(var st in new[]{s.normal,s.hover,s.active,s.focused,s.onNormal,s.onHover,s.onActive,s.onFocused})
            {
                st.background=bg;
                st.textColor=Hex(color);
            }
        }
        GUIStyle Plate(Texture2D bg,int radius,int padx,int pady)
        {
            var s=new GUIStyle {border=Pad(radius+1,radius+1),padding=Pad(padx,pady),margin=Pad(0,3),stretchWidth=true};
            Paint(s,bg,0xeef4f8);
            return s;
        }
        GUIStyle ActionStyle(Texture2D bg,int text,int radius=7)
        {
            var s=Text(12,text);
            Paint(s,bg,text);
            s.fixedHeight=29;s.border=Pad(radius+1,radius+1);s.padding=Pad(5,0);s.margin=Pad(3,4);
            s.alignment=TextAnchor.MiddleCenter;s.wordWrap=false;s.clipping=TextClipping.Clip;
            return s;
        }
        internal MgaTheme(Font font)
        {
            Typeface=font;
            Chrome=Plate(Surface(0x0e1419,0x28343e,12,.94f),12,16,10);
            Mini=Plate(Surface(0x0e1419,0x28343e,10,.94f),10,12,7);
            Card=Plate(Surface(0x151c22,0x2b3741,10,.92f),10,12,9);
            SelectedCard=Plate(Surface(RouteAppearance.SelectedFill,RouteAppearance.SelectedEdge,10),10,12,9);
            HoverCard=Plate(Surface(RouteAppearance.HoverFill,RouteAppearance.HoverEdge,10),10,12,9);
            Accent=Text(12,RouteAppearance.SelectedEdge,true);
            Body=Text(12,0xeef4f8);
            Caption=Text(11,0x8393a0);
            SelectLabel=new GUIStyle(Caption){alignment=TextAnchor.MiddleRight,wordWrap=false};
            SelectedLabel=new GUIStyle(Accent){alignment=TextAnchor.MiddleRight,wordWrap=false};
            Heading=Text(14,0xeef4f8,true);
            Number=Text(17,0xeef4f8,true);
            Clock=Text(26,0xeef4f8,true);
            Title=Text(13,0xeef4f8,true);
            Title.richText=true;Title.alignment=TextAnchor.MiddleCenter;
            Title.fixedHeight=19;Title.wordWrap=false;Title.clipping=TextClipping.Clip;
            Neutral=ActionStyle(Surface(0x1e262d,0x34414c,7),0xd6e0e8);
            Neutral.hover.background=Surface(0x27323b,0x34414c,7);
            Neutral.active.background=Surface(0x182026,0x34414c,7);
            Active=ActionStyle(Surface(0x14323d,0x3ca7c7,7),0xf2f8fb);
            Danger=ActionStyle(Surface(0x3a1e22,0xb84c54,7),0xf8d0d3);
            Alert=Text(12,0xe97272);
            Alert.normal.background=Danger.normal.background;Alert.border=Pad(8,8);Alert.padding=Pad(9,6);
            Success=Text(12,0x4bd18a);
            Caution=Text(12,0xe6b35a);
            Caution.normal.background=Surface(0x30271d,0x705532,7);Caution.padding=Pad(8,5);Caution.border=Pad(8,8);
            Drawer=new GUIStyle(Neutral){alignment=TextAnchor.MiddleLeft,padding=Pad(10,0),fixedHeight=32};
            Drawer.normal.textColor=Hex(0x8393a0);
            Main=ActionStyle(Surface(0x42b7dc,0x7ad7f2,8,1,0x298fb7,7,40,38),0xffffff);
            Main.hover.background=Surface(0x54c7ed,0x7ad7f2,8,1,0x32a0c9,7,40,38);
            Main.active.background=Surface(0x3297be,0x7ad7f2,8,1,0x247797,7,40,38);
            Main.border=Pad(16,16);Main.overflow=Pad(7,7);Main.fixedHeight=38;Main.fontSize=14;Main.fontStyle=FontStyle.Bold;
            Disabled=ActionStyle(Surface(0x264652,0x34414c,8),0x88a1ac);Disabled.fixedHeight=38;
            Input=ActionStyle(Surface(0x0b1014,0x2a3640,6),0xeef4f8,6);
            Input.alignment=TextAnchor.MiddleLeft;Input.padding=Pad(8,0);
            Input.focused.background=Surface(0x0b1014,0x3ca7c7,6);
            On=Surface(0x269ac0,0,9,1,0,0,34,18,1);
            Off=Surface(0x39454e,0,9,1,0,0,34,18,2);
            Track=new GUIStyle(Body){padding=new RectOffset(41,0,0,0),fixedHeight=24,richText=true,wordWrap=false};
            Line=new GUIStyle{fixedHeight=1,stretchWidth=true,margin=Pad(0,5)};
            Line.normal.background=Surface(0x243039,0x243039,0);
        }
        public void Dispose()
        {
            foreach(var t in textures) UnityEngine.Object.Destroy(t);
            textures.Clear();
        }
    }

    public sealed partial class FlightHarness
    {
        MgaTheme theme;
        void Label(string s,params GUILayoutOption[] options)=>GUILayout.Label(s,theme.Body,options);
        bool Button(string s,params GUILayoutOption[] options)=>GUILayout.Button(s,theme.Neutral,options);
        string TextField(string s)=>GUILayout.TextField(s,theme.Input);
        readonly GUIContent trackText=new GUIContent();
        bool Toggle(bool on,string text,params GUILayoutOption[] options)
        {
            trackText.text=text;
            var rect=GUILayoutUtility.GetRect(trackText,theme.Track,options);
            bool click=GUI.Button(rect,text,theme.Track);
            if(Event.current.type==EventType.Repaint)
                GUI.DrawTexture(new Rect(rect.x,rect.y+(rect.height-18)/2,34,18),on?theme.On:theme.Off);
            return click?!on:on;
        }
        int Toolbar(int selectedIndex,string[] labels)
        {
            int result=selectedIndex;
            var rect=GUILayoutUtility.GetRect(0,10000,37,37,labels==Counts?Width(214):ExpandWidth(true));
            float w=(rect.width-6*(labels.Length-1))/labels.Length;
            for(int i=0;i<labels.Length;i++)
                if(GUI.Button(new Rect(rect.x+i*(w+6),rect.y+4,w,29),labels[i],i==selectedIndex?theme.Active:theme.Neutral))
                    result=i;
            return result;
        }
        void Rule()=>GUILayout.Label("",theme.Line);
    }
}
