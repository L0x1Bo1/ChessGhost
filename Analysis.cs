using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;

namespace ChessGhost {
public static class Tempo {
    public static readonly string[] Names={"Пуля","Блиц","Рапид"};
    public static readonly int[] Budget={90,450,1800};
    public static readonly int[] Poll={155,290,450};
    public static readonly int[] Settle={75,115,155};
}
public static class Analysis {
    public const string Sample = "7k/5Q2/6K1/8/8/8/8/8 w - - 0 1";
    public static string Position(string text) {
        if (text == null || text.Length > 160 || text.IndexOfAny(new[]{'\r','\n','\0'}) >= 0) return null;
        var f = text.Trim().Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries);
        if (f.Length != 6 && f.Length != 4) return null;
        if (f[1] != "w" && f[1] != "b") return null;
        if (f[2] == "" || !Regex.IsMatch(f[2], @"^(-|K?Q?k?q?|[A-H]{0,2}[a-h]{0,2})$")) return null;
        bool white = f[1] == "w";
        if (!Regex.IsMatch(f[3], white ? "^(-|[a-h]6)$" : "^(-|[a-h]3)$")) return null;
        if (f.Length == 6 && (!Regex.IsMatch(f[4], "^[0-9]{1,3}$") || !Regex.IsMatch(f[5], "^[1-9][0-9]{0,4}$"))) return null;
        var ranks = f[0].Split('/');
        if (ranks.Length != 8) return null;
        var b = new char[64];
        int[] count = new int[2], pawns = new int[2], kings = new int[2];
        for (int y=0;y<8;y++) {
            int x=0; bool gap=false;
            foreach (char p in ranks[y]) {
                if (p>='1' && p<='8') { if (gap) return null; x+=p-'0'; gap=true; continue; }
                if (x>=8 || "kqrbnpKQRBNP".IndexOf(p)<0) return null;
                gap=false; int c=char.IsUpper(p)?0:1; char kind=char.ToLowerInvariant(p);
                if (++count[c]>16 || (kind=='p' && (y==0 || y==7 || ++pawns[c]>8))) return null;
                if (kind=='k') kings[c]++;
                b[y*8+x++]=p;
            }
            if (x!=8) return null;
        }
        if (kings[0]!=1 || kings[1]!=1) return null;
        if(!Layout.Valid(b,f[2]))return null;
        if (f[3]!="-") {
            int ep = (white?16:40)+f[3][0]-'a', step=white?8:-8;
            if (b[ep]!=0 || b[ep-step]!=0 || b[ep+step]!=(white?'p':'P')) return null;
        }
        // The side that just moved cannot have left its own king in check.
        int king=Array.IndexOf(b,white?'k':'K');
        for (int i=0;i<64;i++) {
            if (b[i]==0 || char.IsUpper(b[i])!=white) continue;
            int dx=king%8-i%8, dy=king/8-i/8, x=Math.Abs(dx), y=Math.Abs(dy);
            char p=char.ToLowerInvariant(b[i]);
            if ((p=='k' && Math.Max(x,y)==1) || (p=='n' && x*y==2) || (p=='p' && x==1 && dy==(white?-1:1))) return null;
            if ((x==y && (p=='q'||p=='b')) || (x*y==0 && (p=='q'||p=='r'))) {
                int step=Math.Sign(dx)+8*Math.Sign(dy), j=i+step;
                while (j!=king && b[j]==0) j+=step;
                if (j==king) return null;
            }
        }
        return string.Join(" ",f)+(f.Length==4?" 0 1":"");
    }

    public static string Best(string input) {
        return Suggest(input,3).Move;
    }
    public static Choice Suggest(string input,int level,int tempo=1) {
        string fen=Position(input);
        if (fen==null) throw new ArgumentException("Неверная позиция FEN");
        int grade=Strength.Draw(level);
        return Search(fen,grade,tempo,level);
    }
    static readonly object gate=new object();
    static Process engine;
    static int ticket;
    static System.Threading.Timer idle;
    static void Release(){
        if(idle!=null){idle.Dispose();idle=null;}
        var p=engine;engine=null;
        if(p==null)return;
        try{p.StandardInput.WriteLine("quit");}catch{}
        try{if(!p.WaitForExit(220))p.Kill();}catch{}
        p.Dispose();
    }
    public static void Stop(){
        lock(gate){ticket++;Release();}
    }
    // Load the network during board selection. Normal searches retry a failed warm-up.
    public static void WarmBullet(){
        try{Search(null,0,0);}catch(Exception){}
    }
    internal static Choice Search(string fen,int grade,int tempo=1,int level=0) {
        int budget=Tempo.Budget[tempo];
        lock(gate){
            int id=++ticket;
            if(idle!=null){idle.Dispose();idle=null;}
            try{
                bool cold=engine==null || engine.HasExited;
                if(cold){
                    Release();
                    string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"stockfish");
                    engine=Process.Start(new ProcessStartInfo(Path.Combine(dir,"stockfish-windows-x86-64-universal.exe")){
                        WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                        RedirectStandardInput=true,RedirectStandardOutput=true
                    });
                    engine.PriorityClass=ProcessPriorityClass.BelowNormal;
                }
                Process p=engine;
                int active=1;
                using(var limit=new System.Threading.Timer(delegate{
                    if(Interlocked.Exchange(ref active,0)==1)try{p.Kill();}catch{}
                },null,budget+(cold?5500:2000),Timeout.Infinite)){
                    try{
                        var w=p.StandardInput;
                        if(cold){
                            // A UTF-8 console puts a byte order mark before the first
                            // line; let an empty line take it.
                            w.AutoFlush=true;w.WriteLine();w.WriteLine("uci");WaitFor(p,"uciok");
                            w.WriteLine("setoption name Threads value 1");
                            w.WriteLine("setoption name Hash value 8");
                        }
                        bool fischer=fen!=null && Regex.IsMatch(fen.Split(' ')[2],"[A-Ha-h]");
                        w.WriteLine("setoption name UCI_Chess960 value "+(fischer?"true":"false"));
                        w.WriteLine("setoption name MultiPV value "+Strength.Width(grade));
                        w.WriteLine("isready");WaitFor(p,"readyok");
                        if(fen==null)return null;
                        w.WriteLine("position fen "+fen);
                        w.WriteLine("go movetime "+budget);
                        var lines=grade==0?null:new Strength.Lines();
                        string move=WaitFor(p,"bestmove ",lines).Split(' ')[1];
                        if(move=="(none)" || move=="0000")return new Choice("",0);
                        if(!Regex.IsMatch(move,"^[a-h][1-8][a-h][1-8][qrbn]?$"))throw new IOException();
                        return lines==null?new Choice(move,0):lines.Pick(move,grade,level);
                    }finally{Interlocked.Exchange(ref active,0);}
                }
            }catch{Release();throw;}
            finally{
                if(engine!=null)idle=new System.Threading.Timer(delegate{lock(gate){if(ticket==id)Release();}},null,tempo==0?40000:25000,Timeout.Infinite);
            }
        }
    }
    static string WaitFor(Process p,string prefix,Strength.Lines lines=null) {
        string line;
        while ((line=p.StandardOutput.ReadLine())!=null) {
            if (line.StartsWith(prefix,StringComparison.Ordinal)) return line;
            if(lines!=null)lines.Add(line);
        }
        throw new IOException("Stockfish не ответил");
    }
}
}

