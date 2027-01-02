using System;
using System.Collections.Generic;

namespace ChessGhost {
// Second opinion for the few squares the ink matcher rejects: glow, move badges
// and other effects of animated boards. It never trains or saves a skin and
// never overrides a square the ink matcher accepted.
public sealed partial class Reader {
    // Correlate a template, painted over the square colour, with the raw square.
    // Tinting or brightening a square disturbs this much less than the ink mask.
    static double Likeness(Tile t,Tile piece,int screen){
        int bg=((t.bg>>16&255)+(t.bg>>8&255)*2+(t.bg&255))/4;
        double top=-1;
        for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
            double n=0,sa=0,sb=0,aa=0,bb=0,ab=0;
            for(int y=1;y<N-1;y++)for(int x=2;x<N-2;x++){
                // Same corners as Sample: coordinate labels and badges.
                if((x<6&&y<6)||(x>=N-6&&y>=N-6)||(x>=N-8&&y<8)||(screen>=56&&x<6&&y>=N-6))continue;
                int q=piece.pixels[y*N+x];
                double a=t.luma[(y+dy)*N+x+dx],b=q==0?bg:q-1;
                n++;sa+=a;sb+=b;aa+=a*a;bb+=b*b;ab+=a*b;
            }
            double va=aa-sa*sa/n,vb=bb-sb*sb/n;
            if(va>1 && vb>1)top=Math.Max(top,(ab-sa*sb/n)/Math.Sqrt(va*vb));
        }
        return top;
    }

    // A glow next to a square raises its noise floor and can erase a low-contrast
    // piece. Match again at several cutoffs; every successful match must agree.
    char Remasked(Tile t,int screen){
        char found='?';
        foreach(int cutoff in new[]{t.cutoff,32,44,60}){
            var copy=new Tile{bg=t.bg,check=t.check,raw=t.raw,sampled=true};
            Mask(copy,screen,cutoff);
            if(copy.ink<35)continue;
            char label;
            try{label=Identify(copy,screen,monochrome);}catch(ArgumentException){continue;}
            if(found!='?' && found!=label)return '?';
            found=label;
        }
        return found;
    }

    // A piece keeps its own colour; badges and glows have another one.
    bool PieceColoured(Tile t){
        foreach(var item in pieces)if(Dist(t.tint,item.Value.tint)<=100)return true;
        return false;
    }

    double Tinted(Tile t,int screen){
        double top=0;
        foreach(var item in pieces)top=Math.Max(top,Colour(t,item.Value,screen));
        return top;
    }

    // A glow can erase a piece from the ink mask or reshape it into another one.
    // Only sampled skins are precise enough to cross-check a weak result.
    bool Suspicious(Tile t,int screen,char label){
        Tile any;
        if(!pieces.TryGetValue('p',out any) || !any.sampled)return false;
        if(label!='.' && t.error<=.17)return false;
        if(label=='.'){if(t.cutoff>32 && Remasked(t,screen)!='?')return true;}
        double best=-1,own=-1;
        foreach(var item in pieces){
            double v=Likeness(t,item.Value,screen);
            best=Math.Max(best,v);
            if(item.Key==label)own=v;
        }
        // A dark piece on a dark square can fall under the ink cutoff entirely,
        // but its own colours are still there.
        return label=='.'?best>=.75 || Tinted(t,screen)>=.5:best-own>.02;
    }

    // A move always empties one square and fills or retakes another. A piece that
    // only vanishes, or only changes kind in place, is an effect painted over it.
    void Restore(Tile[] tiles,char[] cells){
        if(previous==null)return;
        int vacated=0,filled=0,retyped=0;
        for(int i=0;i<64;i++){
            char prior=previous[Id(i,Flipped)];
            if(cells[i]==prior)continue;
            if(cells[i]=='.')vacated++;
            else if(prior=='.')filled++;
            else retyped++;
        }
        if(filled>0 || vacated>0 && retyped>0)return;
        for(int i=0;i<64;i++){
            char prior=previous[Id(i,Flipped)];
            if(cells[i]!=prior && Likeness(tiles[i],pieces[prior],i)>=.35)tiles[i].name=cells[i]=prior;
        }
    }

    // prior is the last confirmed content of the square, or '\0' without history.
    // balance counts, per piece, how many more the confident squares show in a new
    // place than left an old one. Returns '?' when it cannot be told apart safely.
    char Resolve(Tile t,int screen,char prior,bool otherwiseSame,Dictionary<char,int> balance){
        double best=-1,second=-1;
        char top='?';
        foreach(var item in pieces){
            double v=Likeness(t,item.Value,screen);
            if(v>best){second=best;best=v;top=item.Key;}
            else if(v>second)second=v;
        }
        char seen=Remasked(t,screen);
        // Nothing else moved: an effect covers what was there. No piece appears from
        // nowhere, so an empty square needs a very clear match to gain one.
        if(otherwiseSame){
            if(prior=='.'){if(best<.75 && seen=='?')return '.';}
            // A piece cannot change kind where it stands.
            else if(seen==prior || Likeness(t,pieces[prior],screen)>=.25)return prior;
            else return '?';
        }
        if(seen!='?' && (Likeness(t,pieces[seen],screen)>=best-.05 || Colour(t,pieces[seen],screen)>=.5))return seen;
        if(best>=.75 && best-second>=.1)return top;
        // Dark pieces on dark squares correlate badly, so a low score alone does
        // not prove a square empty.
        bool blank=best<=.25 && (t.ink<35 || !PieceColoured(t)) && Tinted(t,screen)<.4;
        if(prior=='\0')return blank?'.':'?';
        // Exactly one kind of piece left its square and has not been seen since.
        char missing='\0';
        int kinds=0;
        foreach(var item in balance)if(item.Value<0){missing=item.Key;kinds++;}
        if(kinds==1 && missing!=prior){
            double v=Likeness(t,pieces[missing],screen);
            if(v>=.35 && v>=best-.05)return missing;
        }
        int arrived;
        if(prior=='.')return blank?'.':'?';
        // Its piece is already seen elsewhere, so the square has been left.
        return balance.TryGetValue(prior,out arrived) && arrived>0 && best<.75?'.':'?';
    }

    // Returns null when no known skin matches nearly the whole board.
    char[] Rescue(Tile[] tiles,Dictionary<char,Tile> current,bool currentShape){
        LoadSkins();
        var sets=new List<Dictionary<char,Tile>>(skins);
        var shapes=new List<bool>(new bool[skins.Count]);
        if(current!=null){sets.Insert(0,current);shapes.Insert(0,currentShape);}
        foreach(bool shape in new[]{false,true}){sets.Add(DefaultTheme(shape));shapes.Add(shape);}

        Dictionary<char,Tile> winner=null;
        bool winnerShape=false;
        char[] cells=null;
        List<int> doubts=null;
        double best=double.MaxValue;
        for(int s=0;s<sets.Count;s++){
            pieces=sets[s];
            var read=new char[64];
            var unsure=new List<int>();
            double loss=0;
            int occupied=0;
            for(int i=0;i<64;i++){
                var t=tiles[i];
                read[i]='.';
                try{
                    if(t.ink>=35){occupied++;read[i]=Identify(t,Id(i,Flipped),shapes[s]);}
                    if(Suspicious(t,i,read[i]))throw new ArgumentException();
                    if(t.ink>=35)loss+=t.error*t.error;
                }
                catch(ArgumentException){read[i]='?';unsure.Add(i);}
            }
            if(unsure.Count>Math.Min(4,Math.Max(1,occupied/6)))continue;
            if(doubts!=null && (unsure.Count>doubts.Count || unsure.Count==doubts.Count && loss>=best))continue;
            winner=sets[s];winnerShape=shapes[s];cells=read;doubts=unsure;best=loss;
        }
        if(winner==null){pieces=current;return null;}
        pieces=winner;monochrome=winnerShape;

        bool same=previous!=null;
        for(int i=0;same && i<64;i++)
            if(cells[i]!='?' && cells[i]!=previous[Id(i,Flipped)])same=false;
        var balance=new Dictionary<char,int>();
        for(int i=0;previous!=null && i<64;i++){
            char was=previous[Id(i,Flipped)],now=cells[i];
            if(now=='?' || now==was)continue;
            int n;
            if(was!='.'){balance.TryGetValue(was,out n);balance[was]=n-1;}
            if(now!='.'){balance.TryGetValue(now,out n);balance[now]=n+1;}
        }
        foreach(int i in doubts){
            char prior=previous==null?'\0':previous[Id(i,Flipped)];
            cells[i]=Resolve(tiles[i],i,prior,same,balance);
            if(cells[i]=='?')
                throw new ArgumentException("Проверь "+Square(Id(i,Flipped))+" и убери подсказки с доски.");
        }
        for(int i=0;i<64;i++)tiles[i].name=cells[i];
        return cells;
    }
}
}
