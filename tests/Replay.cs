// Replays a screen recording of a real game through the watching and reading steps.
// 1. Cut the board out (needs Python with PyAV):  python tests/extract.py game.mp4 frames X Y SIZE
// 2. Build:  csc /main:ChessGhost.Replay /out:replay.exe /reference:System.Drawing.dll
//    /reference:System.Windows.Forms.dll /reference:System.IO.Compression.dll
//    /resource:neo.bin,neo.bin /resource:lichess.bin,lichess.bin /codepage:65001 *.cs tests\Replay.cs
// 3. Run:  replay.exe <copy of skins-v1.bin> frames
// Use a copy of the skins file: the reader saves what it learns.
// The engine, the arrow and the panel's window checks are not part of the replay.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace ChessGhost {
// Plays a recording through the same watching, retrying and reading steps as the panel.
static class Replay {
    static string[] files;
    static int[] times;
    static Bitmap At(int now){
        int i=Array.BinarySearch(times,now);
        if(i<0)i=Math.Max(0,~i-1);
        using(var img=new Bitmap(files[i]))return img.Clone(new Rectangle(0,0,img.Width,img.Height),PixelFormat.Format32bppRgb);
    }
    static Bitmap Calm(ref int now,int count){
        var frames=new Bitmap[count];
        for(int i=0;i<count;i++){if(i>0)now+=55;frames[i]=At(now);}
        return BoardWatch.Median(frames);
    }
    static void Main(string[] a){
        Reader.SkinPath=a[0];
        files=Directory.GetFiles(a[1],"*.jpg");Array.Sort(files);
        times=Array.ConvertAll(files,f=>int.Parse(Path.GetFileNameWithoutExtension(f)));
        var reader=new Reader();var watch=new BoardWatch();var recheck=new Recheck();
        const int Poll=290,Settle=115;
        int lastRead=0;bool unread=false,arrow=false;   // the arrow is up on our turn
        int now=0,end=times[times.Length-1],reads=0,fails=0;
        string fen="",lastError="";bool black=false;
        var thumb=new Bitmap(96,96,PixelFormat.Format32bppRgb);
        while(now<=end){
            using(var frame=At(now))using(var g=Graphics.FromImage(thumb)){
                g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(frame,0,0,96,96);
            }
            watch.Load(thumb);
            bool ready=watch.Ready("",black,now);
            bool rested=now-lastRead>=1200;               // Panel.Reread
            if(!ready){
                if(watch.Pending){now+=Settle;continue;}
                if(!recheck.Due(now) && !(unread && rested)){now+=Poll;continue;}
            }
            if(watch.Noisy && arrow && !rested){unread=true;now+=Poll;continue;}
            unread=false;lastRead=now;
            int started=now,interval=Poll;
            reads++;
            try{
                reader.Cautious=watch.Noisy || !reader.HasPosition;
                string value=null;
                try{
                    using(var image=watch.Noisy && !arrow?Calm(ref now,3):At(now))value=reader.Read(image,null,null);
                }catch(ArgumentException){}
                if(value==null)using(var image=Calm(ref now,5)){
                    try{value=reader.Read(image,null,null);}
                    catch(ArgumentException){
                        if(recheck.Failures<3)throw;
                        var fresh=new Reader{Flipped=reader.Flipped,Cautious=true};
                        try{fresh.Read(image,null,null);}catch(ArgumentException){}
                        using(var again=Calm(ref now,3))value=fresh.Read(again,null,null);
                        reader=fresh;
                        Console.WriteLine((started/1000.0).ToString("0.00")+" FRESH");
                    }
                }
                recheck.Clear();
                black=reader.Flipped;
                if(value.Split(' ')[0]!=fen.Split(' ')[0]){
                    Console.WriteLine((started/1000.0).ToString("0.00")+" POS "+value);
                    lastError="";
                }
                fen=value;
                arrow=reader.White!=black;
                if(!arrow)recheck.Schedule(now,false);
            }catch(ArgumentException ex){
                fails++;
                if(ex.Message!=lastError){Console.WriteLine((started/1000.0).ToString("0.00")+" ERR "+ex.Message);lastError=ex.Message;}
                reader.ResetGrid();recheck.Schedule(now,true);
                interval=recheck.Failures==1?150:Poll;
            }
            now+=interval;
        }
        Console.WriteLine("reads "+reads+" failed "+fails);
    }
}
}
