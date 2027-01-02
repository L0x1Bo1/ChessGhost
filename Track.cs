using System;
using System.Collections.Generic;

namespace ChessGhost {
// Follow a known position by legal moves. Only the squares a move would change
// are examined, so an effect anywhere else cannot lose the board.
public sealed partial class Reader {
    const string Labels="pnbrqkPNBRQK";
    const double EmptyScore=.3,CleanScore=.5,Accept=.35,Margin=.12,Still=.15,SecondPly=.25;
    internal double TrackBest,TrackSecond;
    // Moves found by the last successful follow, and the state they lead to.
    int plies;
    string trackedRights,trackedEp;

    sealed class Step { public char[] board; public string rights,ep; }

    // Share of template pixels whose raw colour matches the piece, lowered by
    // piece-coloured pixels outside it. Lightning changes the square, not these.
    static double Colour(Tile t,Tile p,int screen){
        int pr=p.tint>>16&255,pg=p.tint>>8&255,pb=p.tint&255,mean=0,count=0;
        foreach(short v in p.pixels)if(v>0){mean+=v-1;count++;}
        mean/=Math.Max(1,count);
        int inside=0,hit=0,stray=0;
        for(int y=1;y<N-1;y++)for(int x=2;x<N-2;x++){
            if((x<6&&y<6)||(x>=N-6&&y>=N-6)||(x>=N-8&&y<8)||(screen>=56&&x<6&&y>=N-6))continue;
            int k=y*N+x,c=t.raw[k],r=c>>16&255,g=c>>8&255,b=c&255,q=p.pixels[k];
            bool hue=Math.Abs((r-g)-(pr-pg))<=12 && Math.Abs((g-b)-(pg-pb))<=12;
            if(q!=0){inside++;if(hue && Math.Abs(t.luma[k]-(q-1))<=45)hit++;}
            else if(hue && Math.Abs(t.luma[k]-mean)<=45)stray++;
        }
        return (double)hit/Math.Max(1,inside+stray);
    }

    // How much a square differs from its last confirmed picture, 0..1.
    static double Change(Tile now,Tile before){
        int sum=0,count=0;
        for(int y=2;y<N-2;y++)for(int x=2;x<N-2;x++){
            sum+=Math.Abs(now.luma[y*N+x]-before.luma[y*N+x]);count++;
        }
        return Math.Min(1,sum/(40.0*count));
    }

    static bool Attacked(char[] b,int square,bool byWhite){
        for(int i=0;i<64;i++){
            if(b[i]=='.' || char.IsUpper(b[i])!=byWhite)continue;
            int dx=square%8-i%8,dy=square/8-i/8,x=Math.Abs(dx),y=Math.Abs(dy);
            char p=char.ToLowerInvariant(b[i]);
            if((p=='k' && Math.Max(x,y)==1) || (p=='n' && x*y==2) || (p=='p' && x==1 && dy==(byWhite?-1:1)))return true;
            if((x==y && x>0 && (p=='q'||p=='b')) || (x*y==0 && x+y>0 && (p=='q'||p=='r'))){
                int step=Math.Sign(dx)+8*Math.Sign(dy),j=i+step;
                while(j!=square && b[j]=='.')j+=step;
                if(j==square)return true;
            }
        }
        return false;
    }

    static readonly int[][] Knight={new[]{1,2},new[]{2,1},new[]{2,-1},new[]{1,-2},new[]{-1,-2},new[]{-2,-1},new[]{-2,1},new[]{-1,2}};
    static readonly int[][] Lines={new[]{1,0},new[]{-1,0},new[]{0,1},new[]{0,-1},new[]{1,1},new[]{1,-1},new[]{-1,1},new[]{-1,-1}};

    static List<Step> Moves(char[] b,bool white,string rights,string ep){
        var list=new List<Step>();
        Action<char[],string,bool> add=(next,pass,castle)=>{
            int king=Array.IndexOf(next,white?'K':'k');
            if(king<0 || Attacked(next,king,!white))return;
            list.Add(new Step{board=next,ep=pass,
                rights=Layout.After(rights,new string(b),new string(next),castle,white)});
        };
        Func<int,int,char,char[]> moved=(from,to,piece)=>{
            var next=(char[])b.Clone();next[from]='.';next[to]=piece;return next;
        };
        int target=ep=="-"?-1:('8'-ep[1])*8+ep[0]-'a';
        for(int from=0;from<64;from++){
            char piece=b[from];
            if(piece=='.' || char.IsUpper(piece)!=white)continue;
            int x=from%8,y=from/8;
            char kind=char.ToLowerInvariant(piece);
            if(kind=='p'){
                int dir=white?-1:1,home=white?6:1,row=y+dir;
                if(row<0 || row>7)continue;
                for(int dx=-1;dx<=1;dx++){
                    if(x+dx<0 || x+dx>7)continue;
                    int to=row*8+x+dx;
                    bool capture=b[to]!='.' && char.IsUpper(b[to])!=white;
                    if(dx==0?b[to]!='.':!capture && to!=target)continue;
                    if(row==0 || row==7){
                        foreach(char c in "qrbn")add(moved(from,to,white?char.ToUpperInvariant(c):c),"-",false);
                        continue;
                    }
                    var next=moved(from,to,piece);
                    if(dx!=0 && to==target && !capture)next[y*8+x+dx]='.';
                    add(next,"-",false);
                    if(dx==0 && y==home && b[to+dir*8]=='.')add(moved(from,to+dir*8,piece),Square(to),false);
                }
                continue;
            }
            bool slides=kind=='q'||kind=='r'||kind=='b';
            foreach(var d in kind=='n'?Knight:Lines){
                if(kind=='r' && d[0]*d[1]!=0 || kind=='b' && d[0]*d[1]==0)continue;
                for(int n=1;n<8;n++){
                    int tx=x+d[0]*n,ty=y+d[1]*n;
                    if(tx<0 || tx>7 || ty<0 || ty>7)break;
                    int to=ty*8+tx;
                    if(b[to]!='.' && char.IsUpper(b[to])==white)break;
                    add(moved(from,to,piece),"-",false);
                    if(b[to]!='.' || !slides)break;
                }
            }
        }
        if(rights=="-")return list;
        int rank=white?56:0,at=Array.IndexOf(b,white?'K':'k',rank,8);
        foreach(char c in rights){
            if(char.IsUpper(c)!=white || at<0)continue;
            int rook=Layout.Rook(c);
            if(b[rook]!=(white?'R':'r'))continue;
            int kingTo=rank+(rook>at?6:2),rookTo=rank+(rook>at?5:3);
            var next=(char[])b.Clone();next[at]=next[rook]='.';
            bool clear=true;
            for(int i=Math.Min(at,kingTo);i<=Math.Max(at,kingTo);i++)
                if(next[i]!='.' || Attacked(b,i,!white))clear=false;
            for(int i=Math.Min(rook,rookTo);i<=Math.Max(rook,rookTo);i++)
                if(next[i]!='.')clear=false;
            if(!clear)continue;
            next[kingTo]=white?'K':'k';next[rookTo]=white?'R':'r';
            add(next,"-",true);
        }
        return list;
    }

    // True when one or two legal moves (or none) lead to this position.
    bool Reachable(char[] cells){
        var seen=(char[])cells.Clone();
        if(Flipped)Array.Reverse(seen);
        string wanted=new string(seen);
        if(wanted==previous)return true;
        var first=Moves(previous.ToCharArray(),White,rights,ep);
        foreach(var one in first)if(new string(one.board)==wanted)return true;
        foreach(var one in first)foreach(var two in Moves(one.board,!White,one.rights,one.ep))
            if(new string(two.board)==wanted){
                plies=2;trackedRights=two.rights;trackedEp=two.ep;return true;
            }
        return false;
    }

    // Returns the screen cells of the position the board shows, or null when the
    // known position cannot be the one on screen. Throws while it is unclear.
    char[] Track(Tile[] tiles){
        plies=0;
        Tile any;
        if(previous==null || lastTiles==null || !pieces.TryGetValue('p',out any) || !any.sampled)return null;
        var before=previous.ToCharArray();

        var score=new double[64,13];
        var change=new double[64];
        var mark=new bool[64];
        var sure=new char[64];
        var top=new double[64];
        int[] values=new int[32],usual=new int[2];
        for(int group=0;group<2;group++){
            int n=0;
            for(int i=0;i<64;i++)if(((i+i/8)&1)==group)values[n++]=tiles[i].bg;
            usual[group]=Median(values,n);
        }
        for(int k=0;k<64;k++){
            int i=Id(k,Flipped);
            var t=tiles[i];
            for(int p=0;p<12;p++){
                var piece=pieces[Labels[p]];
                score[k,p]=(Math.Max(0,Likeness(t,piece,i))+Colour(t,piece,i))/2;
                top[k]=Math.Max(top[k],score[k,p]);
            }
            score[k,12]=t.ink<35?CleanScore:EmptyScore;
            change[k]=Change(t,lastTiles[i]);
            mark[k]=Yellow(t.bg)-Yellow(usual[(i+i/8)&1])>30;
            if(t.ink>=35){
                try{
                    // The ink matcher is the strongest witness when it answers.
                    char c=Identify(t,i,monochrome);
                    int p=Labels.IndexOf(c);
                    score[k,p]=Math.Max(score[k,p],.75-t.error);
                    if(t.error<=.17 && score[k,p]>=top[k]-.15)sure[k]=c;
                    top[k]=Math.Max(top[k],score[k,p]);
                }
                catch(ArgumentException){}
            } else if(top[k]<.2)sure[k]='.';
        }

        Step best=null;
        int bestPlies=0;
        double first=0,second=0; // staying put scores zero
        // A claimed piece must be the one the square looks like, or close to it.
        Func<int,char,bool> looks=(k,p)=>{
            if(p=='.')return tiles[Id(k,Flipped)].ink<35 || top[k]<.3;
            double v=score[k,Labels.IndexOf(p)];
            return v>=.25 && v>=top[k]-.15;
        };
        Func<int,char,bool> hidden=(k,p)=>p=='.'?top[k]<.4:tiles[Id(k,Flipped)].ink>=35 && top[k]<.35;
        Action<Step,char[],int> weigh=(step,middle,depth)=>{
            var board=step.board;
            double total=depth==2?-SecondPly:0;
            int changed=0;
            for(int k=0;k<64;k++){
                if(sure[k]!='\0' && sure[k]!=board[k])return;
                if(board[k]==before[k]){
                    // Taken and taken back: the square must still show its piece.
                    if(middle[k]!=before[k]){if(!looks(k,board[k]))return;}
                    // A square the move leaves alone must not have changed into something
                    // else. A piece often leaves only a faint difference behind, so look
                    // closer there. A heavy effect that leaves nothing to make out is fine.
                    else if(change[k]>=(board[k]=='.'?.8:.25) && !looks(k,board[k]) &&
                        !(change[k]>=.8 && hidden(k,board[k])))return;
                    continue;
                }
                if(board[k]!='.' && !looks(k,board[k]))return;
                int now=board[k]=='.'?12:Labels.IndexOf(board[k]),was=before[k]=='.'?12:Labels.IndexOf(before[k]);
                // Every square the move touches must speak for it.
                double term=score[k,now]-score[k,was]+.3*(change[k]-.3)+(mark[k]?.1:0);
                if(term<=0)return;
                total+=term;changed++;
            }
            if(changed==0)return;
            bool other=best!=null && !Equal(best.board,board);
            if(total>first){
                if(other)second=first;
                first=total;best=step;bestPlies=depth;
            } else if(total>second && other)second=total;
        };
        foreach(var one in Moves(before,White,rights,ep)){
            weigh(one,before,1);
            foreach(var two in Moves(one.board,!White,one.rights,one.ep))weigh(two,one.board,2);
        }
        TrackBest=first;TrackSecond=second;

        int contradictions=0;
        for(int k=0;k<64;k++)if(sure[k]!='\0' && sure[k]!=before[k])contradictions++;
        char[] result;
        if(first>=Accept && first-second>=Margin){
            result=(char[])best.board.Clone();
            plies=bestPlies;trackedRights=best.rights;trackedEp=best.ep;
        }
        else if(contradictions>1)return null; // a different game: read it afresh
        else if(first<Still && contradictions==0)result=(char[])before.Clone();
        else throw new ArgumentException("Проверяю ход…");
        if(Flipped)Array.Reverse(result);
        for(int i=0;i<64;i++)tiles[i].name=result[i];
        return result;
    }
    static bool Equal(char[] a,char[] b){
        for(int i=0;i<64;i++)if(a[i]!=b[i])return false;
        return true;
    }
}
}
