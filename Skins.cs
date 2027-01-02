using System;
using System.IO;
using System.Collections.Generic;

namespace ChessGhost {
public sealed partial class Reader {
    // Match silhouette plus ink colour. Hue matters for equal-brightness teams.
    static double SkinError(Tile a,Tile b,double bound){
        double color=Math.Max(0,Dist(a.tint,b.tint)-40)/1500.0;
        if(color>=bound)return bound;
        double best=Error(a,b,bound-color);
        if(best>.065)best=Math.Min(best,.018+ShapeError(a,b,best));
        return color+best;
    }

    char[] Classify(Tile[] tiles){
        var cells=new char[64];
        for(int i=0;i<64;i++){
            Tile t=tiles[i];
            t.name=t.ink<35?'.':lastTiles!=null && t.Same(lastTiles[i])?
                lastTiles[i].name:Identify(t,Id(i,Flipped),monochrome);
            cells[i]=t.name;
            if(Suspicious(t,i,t.name))
                throw new ArgumentException("Проверь "+Square(Id(i,Flipped))+" и убери подсказки с доски.");
        }
        return cells;
    }

    // Undo exactly one plausible first move for training only. Validate the
    // real image, including the moved piece, against the new templates.
    static Tile[] RestoreStart(Tile[] tiles,out bool flip){
        flip=false;
        int from=-1,to=-1;
        for(int i=0;i<64;i++){
            if(Start[i]=='.' && tiles[i].ink>=35){if(to!=-1)return null;to=i;}
            if(Start[i]!='.' && tiles[i].ink<35){if(from!=-1)return null;from=i;}
        }
        if(from<0 || to<0)return null;
        flip=from<16;
        int a=Id(from,flip),b=Id(to,flip);
        if(a>=56 ? Math.Abs(a%8-b%8)*Math.Abs(a/8-b/8)!=2 :
            (a-b!=8 && a-b!=16))return null;
        var copy=(Tile[])tiles.Clone();
        copy[from]=tiles[to];copy[to]=tiles[from];
        return copy;
    }

    bool SameOccupancy(Tile[] tiles){
        if(previous==null || lastTiles==null)return false;
        int changed=0;
        for(int i=0;i<64;i++){
            if((previous[Id(i,Flipped)]=='.')!=(tiles[i].ink<35))return false;
            if(tiles[i].ink>=35 && !tiles[i].Same(lastTiles[i]))changed++;
        }
        return changed>=12;
    }

    char[] Recognize(Tile[] tiles,bool initial,string hint,out bool learned){
        learned=false;
        var current=pieces;
        bool currentShape=monochrome;
        plies=0;
        if(hint==null && Calibrated){
            char[] strict=null;
            try{strict=Classify(tiles);}catch(ArgumentException){}
            if(strict!=null && (initial || previous==null || Reachable(strict)))return strict;
            // Effects hide something: follow the game by its legal moves.
            if(!initial){
                try{
                    var tracked=Track(tiles);
                    if(tracked!=null)return tracked;
                }catch(ArgumentException){if(strict==null)throw;}
            }
            if(strict!=null)return strict;
        }
        bool reskin=SameOccupancy(tiles);
        lastTiles=null;
        if(hint==null){
            bool contrast=HighContrast(tiles);
            for(int n=0;n<2;n++){
                monochrome=n==0?contrast:!contrast;
                pieces=DefaultTheme(monochrome);
                try{return Classify(tiles);}catch(ArgumentException){}
            }
            LoadSkins();
            // Similar artwork can match more than one saved set. Rank only
            // during acquisition. Tracking still compares changed tiles only.
            Dictionary<char,Tile> winner=null;
            char[] match=null;
            double best=double.MaxValue;
            foreach(var set in skins){
                pieces=set;
                char[] cells;
                try{cells=Classify(tiles);}catch(ArgumentException){continue;}
                double loss=0;
                foreach(var tile in tiles)loss+=tile.error*tile.error;
                if(loss>=best)continue;
                best=loss;match=cells;winner=set;
                if(loss==0)break;
            }
            if(match!=null){
                pieces=winner;
                for(int i=0;i<64;i++)tiles[i].name=match[i];
                return match;
            }
        }
        bool flipped=false;
        Tile[] setup=initial?tiles:RestoreStart(tiles,out flipped);
        // Every strict attempt failed. Mid-game, try to explain the odd squares.
        if(setup==null && hint==null){
            var rescued=Rescue(tiles,current,currentShape);
            if(rescued!=null)return rescued;
        }
        char[] result;
        try{
            if(setup!=null){
                Learn(setup,hint,initial?(bool?)null:flipped);
            } else if(reskin && hint==null){
                // A skin was changed without moving. Require all twelve examples.
                Train(tiles,previous,Flipped);
            } else throw new ArgumentException("Новая тема? Выдели доску в начале партии.");
            result=Classify(tiles);
        } catch(ArgumentException){
            // A start position under an effect cannot teach a skin, but may match one.
            if(setup==null || hint!=null)throw;
            var rescued=Rescue(tiles,current,currentShape);
            if(rescued==null)throw;
            return rescued;
        }
        if(setup==null){
            for(int i=0;i<64;i++)if(result[i]!=previous[Id(i,Flipped)])
                throw new ArgumentException("Проверь доску и очередь хода.");
        }
        learned=true;
        return result;
    }

    // Six fixed-size sets of 12 masked 28x28 glyphs, no board or desktop image.
    const string Keys="pnbrqkPNBRQK";
    const int Capacity=6,RecordSize=12*(4+N*N*2);
    static readonly List<Dictionary<char,Tile>> skins=new List<Dictionary<char,Tile>>();
    internal static string SkinPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChessGhost","skins-v1.bin");
    static bool loaded;
    static void LoadSkins(){
        if(loaded)return;
        loaded=true;
        try{
            if(!File.Exists(SkinPath))return;
            using(var src=new BinaryReader(File.OpenRead(SkinPath))){
                long bytes=src.BaseStream.Length;
                if(bytes>Capacity*RecordSize || bytes%RecordSize!=0)return;
                for(int n=0;n<bytes/RecordSize;n++){
                    var set=new Dictionary<char,Tile>();
                    foreach(char name in Keys){
                        var t=new Tile{sampled=true,tint=src.ReadInt32()};
                        for(int i=0;i<t.pixels.Length;i++){
                            short v=src.ReadInt16();
                            if(v<0 || v>256)return;
                            if(v!=0)t.ink++;
                            t.pixels[i]=v;
                        }
                        if(t.ink<35)return;
                        set.Add(name,t);
                    }
                    skins.Add(set);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void Remember(Dictionary<char,Tile> set){
        LoadSkins();
        for(int i=0;i<skins.Count;i++){
            bool same=true;
            foreach(char key in Keys)if(SkinError(set[key],skins[i][key],.09)>.075){same=false;break;}
            if(same)return;
        }
        skins.Insert(0,set);
        if(skins.Count>Capacity)skins.RemoveAt(Capacity);
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(SkinPath));
            string tmp=SkinPath+".tmp";
            using(var dst=new BinaryWriter(File.Create(tmp))){
                foreach(var saved in skins)foreach(char name in Keys){
                    dst.Write(saved[name].tint);
                    foreach(short v in saved[name].pixels)dst.Write(v);
                }
            }
            if(File.Exists(SkinPath))File.Replace(tmp,SkinPath,null);
            else File.Move(tmp,SkinPath);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
}
