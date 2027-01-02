using System;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace ChessGhost {
// Coordinates in the position array run from a8 to h1.
public sealed partial class Reader {
    const string Start="rnbqkbnrpppppppp................................PPPPPPPPRNBQKBNR";
    const int N=28;
    sealed class Tile {
        public int bg, ink, light, tint;
        public bool check, sampled;
        public char name;
        public double error;
        public short[] pixels=new short[N*N];
        public short[] shape;
        public byte[] luma; // every sampled point, background included
        public int[] raw;   // the same points in colour
        public int cutoff;  // distance from bg that counted as ink
        // Lichess outlines are thin. Pool coverage and light separately so
        // antialiasing and fractional board scaling do not erase the details.
        public short[] Shape(){
            if(shape!=null)return shape;
            shape=new short[13*13*2];
            int k=0;
            for(int y=0;y<=N-4;y+=2)for(int x=0;x<=N-4;x+=2){
                int count=0,sum=0;
                for(int j=0;j<4;j++)for(int i=0;i<4;i++){
                    int v=pixels[(y+j)*N+x+i];
                    if(v!=0){count++;sum+=v;}
                }
                shape[k++]=(short)(count*256);shape[k++]=(short)sum;
            }
            return shape;
        }
        public bool Same(Tile other) {
            if(other.ink!=ink || other.light!=light || other.tint!=tint)return false;
            for(int i=0;i<pixels.Length;i++)if(other.pixels[i]!=pixels[i])return false;
            return true;
        }
    }
    Dictionary<char,Tile> pieces;
    Tile[] lastTiles;
    bool monochrome;
    string previous,rights="-",ep="-";
    int number=1,clock;
    public bool Flipped, White=true, Unknown;
    public bool Calibrated {get{return pieces!=null;}}
    public bool HasPosition {get{return previous!=null;}}
    // While set, a new position must be seen by two captures before it counts.
    public bool Cautious;
    string candidate;
    public string Message;
    static bool HighContrast(Tile[] tiles){
        int extreme=0,ink=0;
        foreach(var t in tiles){
            if(t.ink<65)continue;
            ink+=t.ink;
            foreach(short v in t.pixels)if(v>0 && (v<14 || v>=254))extreme++;
            if(ink>=1000)break;
        }
        return ink>0 && extreme*100>ink*30;
    }
    static Dictionary<char,Tile> DefaultTheme(bool contrast) {
        var set=new Dictionary<char,Tile>();
        var stream=typeof(Reader).Assembly.GetManifestResourceStream(contrast?"lichess.bin":"neo.bin");
        if(stream==null)throw new ArgumentException("Сначала выдели доску в начале партии.");
        using(var reader=new BinaryReader(new DeflateStream(stream,CompressionMode.Decompress)))
            foreach(char name in "pnbrqkPNBRQK"){
                var tile=new Tile();
                for(int k=0;k<tile.pixels.Length;k++)if((tile.pixels[k]=reader.ReadInt16())!=0)tile.ink++;
                set.Add(name,tile);
            }
        return set;
    }
    static int Dist(int a,int b) {
        return Math.Abs((a&255)-(b&255))+Math.Abs((a>>8&255)-(b>>8&255))+Math.Abs((a>>16&255)-(b>>16&255));
    }
    static int Median(int[] a,int n) {
        int best=int.MaxValue, v=0;
        for(int i=0;i<n;i++) {
            int cost=0;
            for(int j=0;j<n;j++) cost+=Math.Min(120,Dist(a[i],a[j]));
            if(cost<best) {best=cost;v=a[i];}
        }
        return v;
    }
    int[] xs,ys;
    int gridWidth;
    public void ResetGrid(){gridWidth=0;}
    // Fit the seven internal boundaries, ignoring the outside border and rounded corners.
    static int[] Axis(BitmapData r,int w,bool vertical) {
        int stride=vertical?4:r.Stride,cross=vertical?r.Stride:4;
        int radius=Math.Min(32,w/24);
        var lines=new List<int>();
        var hits=new int[8];
        for(int i=1;i<8;i++){
            int best=7,mid=i*w/8;
            for(int p=mid-radius;p<=mid+radius;p++){
                int votes=0;
                for(int j=0;j<16;j++){
                    int offset=p*stride+((4*j+1+2*(j%2))*w/64)*cross;
                    if(Dist(Marshal.ReadInt32(r.Scan0,offset),Marshal.ReadInt32(r.Scan0,offset-stride))>48)votes++;
                }
                if(votes>best){best=votes;hits[i]=p;}
            }
            if(hits[i]!=0)lines.Add(i);
        }
        double step=w/8.0,origin=0;
        if(lines.Count>=5){
            var slopes=new List<double>();
            foreach(int i in lines)foreach(int j in lines)if(j-i>=3)
                slopes.Add((double)(hits[j]-hits[i])/(j-i));
            slopes.Sort();
            double size=slopes[slopes.Count/2];
            var starts=lines.ConvertAll(i=>hits[i]-i*size);
            starts.Sort();
            double start=starts[starts.Count/2];
            if(Math.Abs(start)<=step*.18 && Math.Abs(start+8*size-w)<=step*.18 &&
               starts.FindAll(x=>Math.Abs(x-start)<=1.4).Count>=5){
                step=size;origin=start;
            }
        }
        var axis=new int[8*N];
        for(int i=0;i<axis.Length;i++)
            axis[i]=Math.Max(0,Math.Min(w-1,(int)Math.Floor(origin+(i+.5)*step/N)));
        return axis;
    }
    static bool RedBackground(int c){
        int red=c>>16&255;
        return red>150 && red>(c>>8&255)+75 && red>(c&255)+75;
    }
    Tile[] Sample(Bitmap img) {
        int w=img.Width;
        if(w<240 || w>8192 || w!=img.Height) throw new ArgumentException("Выдели всю доску размером от 240 пикселей.");
        var grid=new Tile[64];
        // Only sample 224 x 224 points, independent of screen resolution.
        var r=img.LockBits(new Rectangle(0,0,w,w),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try {
            if(gridWidth!=w){xs=Axis(r,w,true);ys=Axis(r,w,false);gridWidth=w;}
            int redTiles=0;
            for(int i=0;i<64 && redTiles<8;i++)
                if(RedBackground(Marshal.ReadInt32(r.Scan0,ys[i/8*N+10]*r.Stride+xs[i%8*N+2]*4)))redTiles++;
            int[] edge=new int[12], raw=new int[N*N];
            for(int i=0;i<64;i++) {
                var t=grid[i]=new Tile{sampled=true};
                for(int y=0;y<N;y++){
                    int row=ys[i/8*N+y]*r.Stride;
                    for(int x=0;x<N;x++) raw[y*N+x]=Marshal.ReadInt32(r.Scan0,row+xs[i%8*N+x]*4)&0xffffff;
                }
                for(int j=0;j<6;j++) {
                    edge[j]=raw[(5+j*3)*N+2]; edge[j+6]=raw[(5+j*3)*N+N-3];
                }
                t.bg=Median(edge,12);
                // Derive the noise floor from the tile rim, excluding outliers
                // such as rank labels. Red ink inside a piece is not a check.
                int red=0;
                for(int k=0;k<edge.Length;k++){
                    int c=edge[k];
                    if(RedBackground(c))red++;
                    edge[k]=Dist(c,t.bg);
                }
                Array.Sort(edge);
                t.cutoff=Math.Max(32,Math.Min(108,edge[8]*2+10));
                t.check=redTiles<8 && red>=4;
                t.raw=(int[])raw.Clone();
                t.luma=new byte[N*N];
                for(int k=0;k<N*N;k++)t.luma[k]=(byte)(((raw[k]>>16)+(raw[k]>>8&255)*2+(raw[k]&255))/4);
                Mask(t,i,t.cutoff);
            }
        } finally {img.UnlockBits(r);}
        return grid;
    }
    // Keep the points that differ enough from the square colour.
    static void Mask(Tile t,int i,int cutoff){
        int rr=0,gg=0,bb=0;
        for(int y=1;y<N-1;y++) for(int x=2;x<N-2;x++) {
            if((x<6&&y<6)||(x>=N-6&&y>=N-6)||(x>=N-8&&y<8)||(i>=56&&x<6&&y>=N-6)) continue;
            int k=y*N+x,c=t.raw[k],d=Dist(c,t.bg);
            if(d<cutoff || (t.check && (c>>16)>(c&255)+32 && (c>>16)>(c>>8&255)+32)) continue;
            int l=((c>>16)+(c>>8&255)*2+(c&255))/4;
            rr+=c>>16;gg+=c>>8&255;bb+=c&255;
            t.pixels[k]=(short)(l+1); t.ink++; t.light+=l;
        }
        if(t.ink>0)t.tint=((rr/t.ink)<<16)|((gg/t.ink)<<8)|(bb/t.ink);
    }
    static double Error(Tile a,Tile b,double bound) {
        int total=a.ink+b.ink;
        double best=bound;
        if(Math.Abs(a.ink-b.ink)>total*best) return best;
        foreach(int shift in shifts) {
            int loss=0, stop=(int)(best*total*100);
            for(int y=1;y<N-1 && loss<stop;y++) for(int i=y*N+2;i<(y+1)*N-2;i++){
                int p=a.pixels[i],q=b.pixels[i+shift];
                if(p!=q) loss+=p==0||q==0?100:Math.Min(145,Math.Abs(p-q));
            }
            if(loss<stop) best=(double)loss/(100*total);
            if(best<.009) break;
        }
        return best;
    }
    static readonly int[] shifts={0,-1,1,-N,N,-N-1,-N+1,N-1,N+1};
    static double ShapeError(Tile a,Tile b,double bound){
        int total=(a.ink+b.ink)*1024;
        if(Math.Abs(a.ink-b.ink)>bound*(a.ink+b.ink))return bound;
        var left=a.Shape();var right=b.Shape();
        int loss=0,stop=(int)(bound*total);
        for(int i=0;i<left.Length;i+=2){
            loss+=Math.Abs(left[i]-right[i])+Math.Abs(left[i+1]-right[i+1]);
            if(loss>=stop)return bound;
        }
        return (double)loss/total;
    }
    static int Id(int i,bool flip){return flip?63-i:i;}
    static bool IsStart(Tile[] tiles) {
        for(int i=0;i<64;i++) if(Start[i]=='.'?tiles[i].ink>34:tiles[i].ink<35) return false;
        return true;
    }
    // Bootstrap a new drawing style once, never on every tracking frame.
    void Learn(Tile[] tiles,string hint,bool? orientation=null) {
        int diff=0;
        for(int i=8;i<16;i++) diff+=tiles[63-i].light/tiles[63-i].ink-tiles[i].light/tiles[i].ink;
        bool flip=orientation??(Math.Abs(diff)<120?Flipped:diff<0);
        if(hint==null){
            for(int attempt=0;attempt<2;attempt++){
                bool style=attempt==0?monochrome:!monochrome;
                pieces=DefaultTheme(style);
                var row=new char[8];
                try {
                    for(int i=0;i<8;i++)row[i]=Identify(tiles[Id(i,flip)],i,style);
                } catch(ArgumentException){continue;}
                hint=Layout.FromRank(new string(row));
                if(hint==null)continue;
                // In some starts White can swap king and rook on move one.
                // Never teach the detector that those two pieces are reversed.
                int king=hint.IndexOf('K');
                if((king==61 && hint[62]=='R') || (king==59 && hint[58]=='R')){
                    int rook=king==61?62:58;
                    try {
                        if(Identify(tiles[Id(king,flip)],king,style)=='R' &&
                           Identify(tiles[Id(rook,flip)],rook,style)=='K'){
                            var swapped=hint.ToCharArray();
                            swapped[king]='R';swapped[rook]='K';hint=new string(swapped);
                        }
                    } catch(ArgumentException){ /* Pair checks below still guard the calibration. */ }
                }
                break;
            }
        }
        // A conventional setup can teach a theme with completely new artwork.
        Train(tiles,hint??Start,flip);
    }
    void Train(Tile[] tiles,string layout,bool flip){
        var set=new Dictionary<char,Tile>();
        for(int i=0;i<64;i++) {
            char p=layout[i]; if(p=='.')continue;
            Tile a=tiles[Id(i,flip)];
            if(set.ContainsKey(p)) {
                if(SkinError(a,set[p],.5)>.25) throw new ArgumentException("Проверь рамку или введи в FEN первый ряд (a–h).");
            } else set.Add(p,a);
        }
        foreach(var p in set) foreach(var q in set)
            if(p.Key!=q.Key && SkinError(p.Value,q.Value,.1)<.045) throw new ArgumentException("Фигуры неразличимы. Увеличь доску.");
        if(set.Count!=12)throw new ArgumentException("Сначала выдели доску в начале партии.");
        Flipped=flip;pieces=set;
    }
    static string Square(int i){return ""+(char)('a'+i%8)+(char)('8'-i/8);}
    char Identify(Tile t,int i,bool shape) {
        if(t.ink<35) return '.';
        double best=.26,second=.30;
        char piece='?';
        foreach(var item in pieces) {
            double v=item.Value.sampled ? SkinError(t,item.Value,second) :
                shape?ShapeError(t,item.Value,second):Error(t,item.Value,second);
            if(v<best) {second=best;best=v;piece=item.Key;}
            else if(v<second)second=v;
        }
        if(piece=='?' || second-best<.018) throw new ArgumentException("Проверь "+Square(i)+" и убери подсказки с доски.");
        t.error=best;
        return piece;
    }
    static int Highlight(Tile[] t,string cells,bool flip) {
        int[] values=new int[32],baseColor=new int[2];
        for(int group=0;group<2;group++) {
            int n=0;
            for(int i=0;i<64;i++) if(((i+i/8)&1)==group)values[n++]=t[i].bg;
            baseColor[group]=Median(values,n);
        }
        // Textured boards differ all over, so fall back to the yellow move mark.
        for(int pass=0;pass<2;pass++){
            int changes=0,to=-1,pieces=0;
            for(int i=0;i<64;i++){
                int usual=baseColor[(i+i/8)&1];
                if(t[i].check || (pass==0?Dist(t[i].bg,usual)<=48:Yellow(t[i].bg)-Yellow(usual)<=30))continue;
                changes++;
                int k=Id(i,flip);
                if(cells[k]!='.') {pieces++;to=k;}
            }
            if(changes==2 && pieces==1)return to;
        }
        return -1;
    }
    static int Yellow(int c){return Math.Min(c>>16&255,c>>8&255)-(c&255);}
    // A single initial pawn or knight move is enough to orient either view.
    static bool FirstMove(char[] cells,bool flip,string layout,out int from,out int to){
        from=to=-1;
        for(int i=0;i<64;i++){
            char p=cells[Id(i,flip)];
            if(p==layout[i])continue;
            if(p=='.' && from<0 && (layout[i]=='P'||layout[i]=='N'))from=i;
            else if(layout[i]=='.' && to<0 && (p=='P'||p=='N'))to=i;
            else return false;
        }
        if(from<0 || to<0 || cells[Id(to,flip)]!=layout[from])return false;
        if(layout[from]=='P')return from-to==8 || from-to==16;
        return Math.Abs(from/8-to/8)*Math.Abs(from%8-to%8)==2;
    }
    public bool NewGame { get; private set; }
    static int HomePieces(char[] cells,bool flip) {
        int count=0;
        for(int i=0;i<16;i++){
            if(char.IsLower(cells[Id(i,flip)]))count++;
            if(char.IsUpper(cells[Id(63-i,flip)]))count++;
        }
        return count;
    }
    public string Read(Bitmap image,bool? side,string hint=null) {
        // A transition frame must not destroy the last confirmed board or theme.
        var oldPieces=pieces;var oldTiles=lastTiles;
        bool oldContrast=monochrome,oldFlip=Flipped;
        string oldBoard=previous;
        try {return Decode(image,side,oldBoard,oldFlip,hint);}
        catch {
            pieces=oldPieces;lastTiles=oldTiles;monochrome=oldContrast;
            previous=oldBoard;Flipped=oldFlip;throw;
        }
    }
    string Decode(Bitmap image,bool? side,string oldBoard,bool oldFlip,string hint) {
        var tiles=Sample(image);
        bool initial=IsStart(tiles);
        bool learned;
        var cells=Recognize(tiles,initial,hint,out learned);
        if(hint==null && !learned && plies==0)Restore(tiles,cells);
        int origin=-1,destination=-1;
        string layout=Layout.Opening(cells,false);
        if(layout!=null)Flipped=false;
        else if((layout=Layout.Opening(cells,true))!=null)Flipped=true;
        bool opening=layout!=null && !initial && FirstMove(cells,Flipped,layout,out origin,out destination);
        // On rematch the server may already have played several plies.
        // Only infer orientation from a near-complete starting army.
        if(layout==null && HomePieces(cells,!Flipped)>=26)Flipped=!Flipped;
        if(Flipped)Array.Reverse(cells);
        string now=new string(cells);
        bool firstCastle=initial && layout!=null && now!=layout && Layout.Castle(layout,now,Layout.Rights(layout),true);
        bool replyCastle=initial && !White && Layout.Castle(oldBoard,now,rights,false);
        bool fresh=oldBoard!=null && (Flipped!=oldFlip ||
            (now==layout && oldBoard!=layout && !replyCastle) ||
            ((opening || firstCastle) && oldBoard!=layout && oldBoard!=now));
        if(fresh){previous=null;side=null;}
        bool same=now==previous, start=now==layout && !replyCastle && !same;
        bool next=White, unknown=Unknown;
        string castle=rights, pass=ep;
        int full=number,half=clock;
        if(start) {
            next=true;castle=Layout.Rights(layout);pass="-";full=1;half=0;unknown=false;
        } else if(firstCastle){
            next=false;castle=Layout.After(Layout.Rights(layout),layout,now,true,true);
            pass="-";full=1;half=1;unknown=false;
        } else if(opening){
            next=false;castle=Layout.Rights(layout);pass=origin-destination==16?Square(origin-8):"-";
            full=1;half=layout[origin]=='P'?0:1;unknown=false;
        } else if(!same && plies>0) {
            // The moves are known, so the state follows from them.
            next=plies==2?White:!White;castle=trackedRights;pass=trackedEp;
            if(plies==2 || !White)full++;
            bool quiet=true;
            for(int i=0;i<64;i++)if(previous[i]!=now[i] &&
                (char.ToLowerInvariant(previous[i])=='p' || previous[i]!='.' && now[i]!='.'))quiet=false;
            half=quiet?half+plies:0;
        } else if(!same) {
            int to=-1,from=-1,changed=0,arrivals=0,whiteArrivals=0,whiteDepartures=0;
            if(previous!=null)for(int i=0;i<64;i++)if(previous[i]!=now[i]) {
                changed++;
                if(now[i]=='.'){from=i;if(char.IsUpper(previous[i]))whiteDepartures++;}
                else {to=i;arrivals++;if(char.IsUpper(now[i]))whiteArrivals++;}
            }
            bool mover=whiteArrivals==1;
            bool one=arrivals==1 && changed==2 && from>=0 &&
                char.IsUpper(previous[from])==mover &&
                (previous[from]==now[to] || (char.ToLowerInvariant(previous[from])=='p' && (to<8||to>=56))) &&
                (previous[to]=='.'||char.IsUpper(previous[to])!=mover);
            if(changed==3 && arrivals==1 && Square(to)==ep && now[to]==(White?'P':'p'))one=true;
            bool castled=changed>=2 && changed<=4 && Layout.Castle(previous,now,castle,White);
            if(castled)one=true;
            pass="-";
            if(one) {
                next=castled?!White:!mover;
                if(next)full++;
                half=arrivals==1 && (previous[to]!='.' || char.ToLowerInvariant(now[to])=='p')?0:half+1;
                if(changed==2 && Math.Abs(from-to)==16 && char.ToLowerInvariant(now[to])=='p')pass=Square((from+to)/2);
            } else {
                int hi=Highlight(tiles,now,Flipped);
                int wk=now.IndexOf('K'),bk=now.IndexOf('k');
                bool whiteCheck=wk>=0 && tiles[Id(wk,Flipped)].check;
                bool blackCheck=bk>=0 && tiles[Id(bk,Flipped)].check;
                // A fast reply can arrive between two polls, even with highlights disabled.
                bool pair=whiteDepartures==1 && ((changed==4 && arrivals==2 && whiteArrivals==1) ||
                    (changed==3 && arrivals==1 && mover!=White && previous[from]!='.'));
                if(whiteCheck!=blackCheck)next=whiteCheck;
                else if(hi>=0)next=char.IsLower(now[hi]);
                else if(pair)next=White;
                else if(!side.HasValue)throw new ArgumentException("Выбери, чей ход, и повтори разбор.");
                if(pair && next==White){
                    full++;
                    int home=next?8:48,step=next?8:-8;
                    char pawn=next?'p':'P';
                    for(int i=home;i<home+8;i++)
                        if(previous[i]==pawn && now[i]=='.' && previous[i+step]=='.' && now[i+step]=='.' &&
                           previous[i+2*step]=='.' && now[i+2*step]==pawn)pass=Square(i+step);
                }
                else {castle="-";unknown=true;full=1;}
                half=0;
            }
            castle=Layout.After(castle,previous,now,castled,White);
        }
        if(side.HasValue && side.Value!=next){next=side.Value;pass="-";}
        var fen=new StringBuilder();
        for(int i=0;i<64;i+=8){
            int gaps=0;
            if(i!=0)fen.Append('/');
            for(int j=i;j<i+8;j++){
                if(now[j]=='.'){gaps++;continue;}
                if(gaps!=0)fen.Append(gaps);
                gaps=0;fen.Append(now[j]);
            }
            if(gaps!=0)fen.Append(gaps);
        }
        string result=fen+(next?" w ":" b ")+castle+" "+pass+" "+half+" "+full;
        if(Analysis.Position(result)==null)throw new ArgumentException("Проверь доску и очередь хода.");
        if(Cautious && now!=previous && now!=candidate){candidate=now;throw new ArgumentException("Проверяю позицию…");}
        candidate=null;
        if(learned)Remember(pieces);
        NewGame=fresh;
        lastTiles=tiles;previous=now;rights=castle;ep=pass;number=full;clock=half;White=next;Unknown=unknown;
        Message=(castle!="-" && "KQkq".IndexOf(castle[0])<0?"Chess960 · ":"")+
            (next?"Ход белых":"Ход чёрных")+(unknown?" · нет полной истории для рокировки и взятия на проходе":"");
        return result;
    }
}
}


