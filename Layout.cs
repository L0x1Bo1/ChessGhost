using System;

namespace ChessGhost {
// Board indices run from a8 to h1. File letters in Shredder-FEN identify the
// original rooks even when the king or a rook starts on its destination.
internal static class Layout {
    internal static string FromRank(string row) {
        if(row==null || row.Length!=8)return null;
        row=row.ToLowerInvariant();
        char[] sorted=row.ToCharArray();
        Array.Sort(sorted);
        if(new string(sorted)!="bbknnqrr")return null;
        return row+"pppppppp................................PPPPPPPP"+row.ToUpperInvariant();
    }
    internal static string Opening(char[] cells,bool flip) {
        for(int i=8;i<16;i++)if(cells[flip?63-i:i]!='p')return null;
        var row=new char[8];
        for(int i=0;i<8;i++)row[i]=cells[flip?63-i:i];
        return FromRank(new string(row));
    }
    internal static string Rights(string layout) {
        if(layout.StartsWith("rnbqkbnr",StringComparison.Ordinal))return "KQkq";
        // Other symmetric shuffles do not imply Chess960 castling rights.
        int k=layout.IndexOf('k');
        if(k<layout.IndexOf('r') || k>layout.LastIndexOf('r') ||
           ((layout.IndexOf('b')^layout.LastIndexOf('b'))&1)==0)return "-";
        string files=""+(char)('a'+layout.LastIndexOf('r'))+(char)('a'+layout.IndexOf('r'));
        return files.ToUpperInvariant()+files;
    }
    internal static int Rook(char c) {
        char file=char.ToLowerInvariant(c);
        return (char.IsUpper(c)?56:0)+(file=='k'?7:file=='q'?0:file-'a');
    }
    internal static bool Valid(char[] board,string rights) {
        if(rights=="-")return true;
        int seen=0;
        foreach(char c in rights){
            bool white=char.IsUpper(c);
            int home=white?56:0,rook=Rook(c),king=Array.IndexOf(board,white?'K':'k',home,8);
            if(king<0 || board[rook]!=(white?'R':'r'))return false;
            if("KQkq".IndexOf(c)>=0 && king!=home+4)return false;
            int bit=1<<((white?2:0)+(rook>king?1:0));
            if((seen&bit)!=0)return false;
            seen|=bit;
        }
        return true;
    }
    internal static bool Castle(string before,string now,string rights,bool white) {
        if(before==null || rights=="-" || before==now)return false;
        int home=white?56:0,k=before.IndexOf(white?'K':'k');
        if(k<home || k>=home+8)return false;
        foreach(char c in rights){
            if(char.IsUpper(c)!=white)continue;
            int r=Rook(c),kt=home+(r>k?6:2),rt=home+(r>k?5:3);
            if(before[r]!=(white?'R':'r') || now[kt]!=before[k] || now[rt]!=before[r])continue;
            var copy=before.ToCharArray();
            copy[k]=copy[r]='.';
            if(copy[kt]!='.' || copy[rt]!='.')continue;
            copy[kt]=before[k];copy[rt]=before[r];
            if(new string(copy)==now)return true;
        }
        return false;
    }
    internal static string After(string rights,string before,string now,bool castle,bool white) {
        if(before==null || rights=="-")return "-";
        string keep="";
        foreach(char c in rights){
            bool light=char.IsUpper(c);
            int king=before.IndexOf(light?'K':'k'),rook=Rook(c);
            if(castle && light==white)continue;
            if(king>=0 && now[king]==before[king] && now[rook]==before[rook])keep+=c;
        }
        return keep==""?"-":keep;
    }
}
}
