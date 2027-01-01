using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ChessGhost {
public sealed class Choice {
    public readonly string Move;
    public readonly int Grade;
    public Choice(string move,int grade){Move=move;Grade=grade;}
}
public static class Strength {
    public const int Mix=4;
    public static readonly string[] Names={"Легко","Баланс","Сильно","Макс.","Микс"};
    public static readonly string[] Grades={"Лучший ход","Хороший ход","Неточность","Ошибка","Зевок"};
    // Cumulative targets, with fallback to a stronger move.
    static readonly int[,] odds={{32,65,84,96},{85,100,100,100},{95,100,100,100},{100,100,100,100},{52,80,95,100}};
    static readonly Random rng=new Random();
    // Choose once per board, not on each retry or each engine invocation.
    public sealed class Series {
        int remaining,soft,current=-1;
        public void NewGame(){current=-1;}
        public int Resolve(int level){
            if(level!=Mix)return level;
            if(current>=0)return current;
            lock(rng){
                if(remaining==0){remaining=5;soft=rng.Next(1,3);}
                current=rng.Next(remaining)<soft?Mix:rng.Next(1,3);
                remaining--;
                if(current==Mix)soft--;
            }
            return current;
        }
    }
    public static int Draw(int level,int roll) {
        for(int i=0;i<4;i++) if(roll<odds[level,i]) return i;
        return 4;
    }
    public static int Draw(int level){lock(rng)return Draw(level,rng.Next(100));}
    public static int Width(int grade){return grade==0?1:grade==1?2:grade==2?5:grade==3?8:12;}
    public static string Summary(int level){
        if(level==Mix)return "Баланс / Сильно · 1–2 из 5 слабее";
        if(level==1)return "Лучший ход ≥ 85% · допуск 0,18 пешки";
        if(level==2)return "Лучший ход ≥ 95% · допуск 0,08 пешки";
        if(level==3)return "Всегда первый выбор Stockfish";
        return "Сильные "+odds[level,1]+"% · Неточности "+(odds[level,2]-odds[level,1])+
          "% · Ошибки "+(odds[level,3]-odds[level,2])+"% · Зевки "+(100-odds[level,3])+"%";
    }
    static string FileName(bool tempo) {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChessGhost",tempo?"tempo.txt":"strength.txt");
    }
    public static int Load(bool tempo=false){
        string file=FileName(tempo);
        try {int n;if(File.Exists(file)&&int.TryParse(File.ReadAllText(file),out n)&&n>=0&&n<(tempo?Tempo.Names.Length:Names.Length))return n;}
        catch(IOException){} catch(UnauthorizedAccessException){}
        return 1;
    }
    public static bool Save(int n,bool tempo=false){
        string file=FileName(tempo);
        try {Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file,n.ToString());return true;}
        catch(IOException){} catch(UnauthorizedAccessException){}return false;
    }

    // Keep only contiguous, exact scores at a common depth. The last UCI
    // update at the time limit can contain bounds or mixed search depths.
    public sealed class Lines {
        struct Line {public string Move;public int Score;}
        readonly List<Line> current=new List<Line>(), saved=new List<Line>();
        int depth,savedDepth,latest;
        bool mate;
        static readonly Regex info=new Regex(@"^info depth (\d+) .*?multipv (\d+) score (cp|mate) (-?\d+) .*?\bpv ([a-h][1-8][a-h][1-8][qrbn]?)(?: |$)");
        public void Add(string s){
            if(!s.StartsWith("info depth ",StringComparison.Ordinal))return;
            bool bound=s.Contains("upperbound")||s.Contains("lowerbound");
            var m=info.Match(s);if(!m.Success)return;
            int d=int.Parse(m.Groups[1].Value),rank=int.Parse(m.Groups[2].Value);
            if(rank==1){Store();current.Clear();depth=d;latest=Math.Max(latest,d);mate=m.Groups[3].Value=="mate";}
            if(bound || d!=depth || rank!=current.Count+1 || d<5)return;
            int cp=int.Parse(m.Groups[4].Value);
            if(m.Groups[3].Value=="mate")cp=cp>0?30000:-30000;
            if(rank>1 && cp>current[rank-2].Score)return;
            current.Add(new Line{Move=m.Groups[5].Value,Score=cp});
        }
        void Store(){
            if(current.Count<2 || depth<savedDepth ||
              (depth==savedDepth && current.Count<saved.Count))return;
            saved.Clear();saved.AddRange(current);savedDepth=depth;
        }
        public Choice Pick(string best,int target,int level=0){
            Store();
            var fallback=new Choice(best,0);
            if(target==0 || level==3 || mate || saved.Count<2 || Math.Abs(saved[0].Score)>=29000)return fallback;
            if(level==Mix && (savedDepth<7 || savedDepth<latest-1 || saved[0].Move!=best))return fallback;
            if(level>0 && level!=Mix){
                // Only vary when the last complete pair still agrees with bestmove.
                if(savedDepth<10 || savedDepth!=latest || saved[0].Move!=best ||
                   Math.Abs(saved[0].Score)>150 || saved[1].Move==best ||
                   saved[0].Score-saved[1].Score>(level==1?18:8))return fallback;
                return new Choice(saved[1].Move,1);
            }
            int bestIndex=saved.FindIndex(x=>x.Move==best);
            if(bestIndex<0 || saved[0].Score-saved[bestIndex].Score>50)return fallback;
            int found=0,n=0;
            string pick=best;
            for(int i=1;i<saved.Count;i++){
                var line=saved[i];
                int loss=saved[0].Score-line.Score;
                if(loss>(level==Mix?155:550) || Math.Abs(line.Score)>=29000)break;
                int grade=loss<=50?1:loss<=120?2:loss<=250?3:4;
                if(grade>target)break;
                if(line.Move==best)continue;
                if(grade!=found){found=grade;n=0;}
                lock(rng)if(rng.Next(++n)==0)pick=line.Move;
            }
            return new Choice(pick,found);
        }
    }
}
}
