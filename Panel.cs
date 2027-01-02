using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace ChessGhost {
public sealed class Panel : Form {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [STAThread] public static void Main() {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.Run(new Panel());
    }
    readonly Arrow arrow=new Arrow();
    readonly Color muted=Ui.Muted;
    readonly Icon appIcon,logo;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string text);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        int dark=1,caption=Ui.Canvas.R|(Ui.Canvas.G<<8)|(Ui.Canvas.B<<16);
        DwmSetWindowAttribute(Handle,20,ref dark,4);
        DwmSetWindowAttribute(Handle,35,ref caption,4);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(logo!=null)g.DrawIcon(logo,Box(18,14,48,48));
        Ui.Fill(g,Box(18,173,352,72),Px(11),Ui.Notice,Color.FromArgb(37,66,103));
        Ui.Mark(g,"info",Px(31),Px(185),scale,Ui.Accent);
        Ui.Fill(g,Box(18,286,352,41),Px(10),Ui.Track,Ui.Line);
        Ui.Fill(g,Box(18,396,352,41),Px(10),Ui.Track,Ui.Line);
        Ui.Fill(g,Box(18,498,232,40),Px(9),Ui.Field,fen.Focused?Ui.Edge:Ui.Line);
        using(var line=new Pen(Ui.Line)){
            g.DrawLine(line,Px(19),Px(455),Px(369),Px(455));
            g.DrawLine(line,Px(19),Px(556),Px(369),Px(556));
        }
    }
    readonly TextBox fen=new TextBox();
    readonly Label status;
    readonly Button go,pick,flip,scan,turn,auto;
    readonly Timer timer=new Timer{Interval=350};
    readonly BoardWatch watch=new BoardWatch();
    int generation;
    bool paused;
    int lostSince,lastRead;
    bool unread;
    // Shortest pause between two reads of a restless board while the arrow is up.
    const int Reread=1200;
    readonly Button[] levels=new Button[Strength.Names.Length];
    readonly Strength.Series series=new Strength.Series();
    readonly Button[] tempos=new Button[3];
    readonly Label timing;
    int tempo=Strength.Load(true);
    readonly Label odds;
    int level=Strength.Load(),grade;
    readonly Label state;
    Reader reader=new Reader();
    bool? side;
    readonly float scale;
    Rectangle board;
    string last="";
    bool black,busy;
    int Px(int x) {return (int)Math.Round(x*scale);}
    Rectangle Box(int x,int y,int w,int h) {return new Rectangle(Px(x),Px(y),Px(w),Px(h));}
    Font Face(int size,bool bold) {return new Font(bold && size<20?"Segoe UI Semibold":"Segoe UI",Px(size),bold && size>=20?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    Label Txt(string text,int x,int y,int w,int h,int size,Color color,bool bold) {
        var l=new LocalLabel{Text=text,Bounds=Box(x,y,w,h),ForeColor=color,Font=Face(size,bold),TextAlign=ContentAlignment.MiddleLeft};
        Controls.Add(l); return l;
    }
    Button Btn(string title,int x,int y,int w,int h,EventHandler action,string type="",string mark=""){
        var b=new ActionButton{Text=title,Bounds=Box(x,y,w,h),Cursor=Cursors.Hand,Kind=type,Mark=mark,
            ScaleUnit=scale,Font=Face(type=="link"?13:14,type!="link"),ForeColor=ForeColor,
            BackColor=type=="seg"?Ui.Track:BackColor};
        b.Click+=action;Controls.Add(b);return b;
    }
    void ChoiceStyle(Button button,bool on){
        var b=(ActionButton)button;b.Chosen=on;b.AccessibleDescription=Language.Text(on?"Выбрано":"Не выбрано");b.Invalidate();
    }
    void Switch(bool on){
        ChoiceStyle(auto,on);auto.AccessibleName=Language.Text(on?"Авто включено":"Авто выключено");
    }
    void FenHint(){
        fen.AccessibleName=Language.Text("Позиция FEN");
        if(fen.IsHandleCreated)SendMessage(fen.Handle,0x1501,IntPtr.Zero,Language.Text("FEN или ряд a–h"));
    }
    void ChangeLanguage(object sender,EventArgs e){
        bool saved=Language.Toggle();
        foreach(Control c in Controls)
            if(c is ActionButton || c is LocalLabel)c.Text=(string)c.Tag;
        FenHint();ShowLevel();Switch(timer.Enabled);
        if(!saved)status.Text="Язык изменён до закрытия.";
    }
    public Panel() {
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=Math.Min(Math.Max(1f,g.DpiX/96f),Math.Max(.82f,(Screen.PrimaryScreen.WorkingArea.Height-45)/609f));
        Text="ChessGhost";ClientSize=new Size(Px(388),Px(609));
        StartPosition=FormStartPosition.Manual;
        BackColor=Ui.Canvas;ForeColor=Ui.Text;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        var screen=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(Math.Max(screen.Left,screen.Right-Width-18),screen.Top+Math.Max(0,Math.Min(38,screen.Height-Height-6)));
        using(var stream=typeof(Panel).Assembly.GetManifestResourceStream("ChessGhost.ico")){
            if(stream!=null){
                appIcon=new Icon(stream,32,32);Icon=appIcon;stream.Position=0;logo=new Icon(stream,Px(48),Px(48));
            }
        }
        Txt("ChessGhost",76,11,190,31,23,ForeColor,true);
        Txt("Stockfish 19",77,42,84,22,13,muted,false);
        Btn("Language · RU",163,42,100,22,ChangeLanguage,"link");
        auto=Btn("Авто",266,20,104,36,Toggle,"toggle");Switch(false);
        timer.Tick+=TickBoard;
        pick=Btn("Выделить доску",18,77,172,40,Pick,"","target");
        scan=Btn("Найти ход",198,77,172,40,Scan,"primary","search");
        flip=Btn("Снизу белые",18,125,172,36,delegate {
            if(busy)return;
            black=!black;reader.Flipped=black;UpdateFlip();
            if(timer.Enabled){watch.Reset();last="";arrow.Clear();}else Display();
        },"","white");
        turn=Btn("Ход · авто",198,125,172,36,delegate {
            if(busy)return;
            watch.Reset();side=side==null?(bool?)true:side==true?(bool?)false:null;
            TurnLabel();arrow.Clear();
        },"","turn");
        status=Txt("Выдели доску для анализа",58,177,304,36,14,Ui.Accent,true);
        state=Txt("В режиме «Авто» твои фигуры снизу.",58,210,304,34,13,Color.FromArgb(188,204,226),false);
        status.BackColor=state.BackColor=Ui.Notice;
        Txt("Сила игры",17,254,175,27,15,ForeColor,true);
        for(int i=0;i<levels.Length;i++) {
            int n=i;
            int left=i*344/levels.Length,right=(i+1)*344/levels.Length;
            levels[i]=Btn(Strength.Names[i],22+left,290,right-left-1,33,delegate {
                if(busy || n==level)return;
                level=n;last="";arrow.Clear();watch.Reset();ShowLevel();
                status.Text=Strength.Save(level)?"Режим «"+Strength.Names[level]+"»":"Настройка действует до закрытия.";
            },"seg");
        }
        odds=Txt("",18,330,354,24,12,muted,false);
        Txt("Темп",17,364,130,27,15,ForeColor,true);
        timing=Txt("",152,364,220,27,13,Ui.Accent,false);timing.TextAlign=ContentAlignment.MiddleRight;
        string[] marks={"bolt","watch","clock"};
        for(int i=0;i<tempos.Length;i++){
            int n=i;
            tempos[i]=Btn(Tempo.Names[i],22+i*115,400,114,33,delegate {
                if(busy || n==tempo)return;
                tempo=n;last="";arrow.Clear();watch.Reset();ShowLevel();
                if(timer.Enabled)timer.Interval=Tempo.Settle[tempo];
                status.Text=Strength.Save(tempo,true)?"Темп «"+Tempo.Names[tempo]+"»":"Темп действует до закрытия.";
            },"seg",marks[i]);
        }
        ShowLevel();
        Txt("Позиция FEN",17,464,140,28,15,ForeColor,true);
        Btn("Пример",181,464,74,28,delegate {if(busy)return;StopAuto();fen.Text=Analysis.Sample;fen.Focus();},"link");
        Btn("Сброс темы",259,464,117,28,delegate {
            if(busy)return;
            StopAuto();reader=new Reader();series.NewGame();side=null;TurnLabel();fen.Clear();arrow.Clear();
            board=Rectangle.Empty;pick.Text="Выделить доску";
            state.Text="Выдели новую доску в стартовой позиции.";
            status.Text="Калибровка сброшена.";
        },"link","reset");
        fen.BorderStyle=BorderStyle.None;fen.Font=Face(14,false);fen.BackColor=Ui.Field;fen.ForeColor=ForeColor;
        fen.Bounds=Box(30,508,208,23);fen.MaxLength=160;FenHint();
        fen.HandleCreated+=delegate {FenHint();};
        Controls.Add(fen);
        go=Btn("Разобрать",258,498,112,40,Analyze);
        Btn("Chess.com",12,565,106,34,delegate {
            try {Process.Start("https://www.chess.com/analysis");}catch{status.Text="Открой chess.com/analysis";}
        },"link","out");
        Btn("Lichess",121,565,88,34,delegate {
            try {Process.Start("https://lichess.org/analysis");}catch{status.Text="Открой lichess.org/analysis";}
        },"link","out");
        Btn("Убрать стрелку",222,565,154,34,delegate {arrow.Clear();},"link","hide");
        fen.TextChanged+=delegate {last="";arrow.Clear();status.Text=fen.TextLength>0?"Enter   ·   Найти ход":"Выдели доску для анализа";};
        AcceptButton=scan;ActiveControl=scan;KeyPreview=true;
        fen.Enter+=delegate {AcceptButton=go;Invalidate(Box(18,498,232,40));};
        fen.Leave+=delegate {AcceptButton=scan;Invalidate(Box(18,498,232,40));};
        KeyDown+=delegate(object sender,KeyEventArgs e) {if(e.KeyCode==Keys.Escape)arrow.Clear();};
    }
    void ShowLevel(){
        for(int i=0;i<levels.Length;i++)ChoiceStyle(levels[i],i==level);
        odds.Text=Strength.Summary(level);
        for(int i=0;i<tempos.Length;i++)ChoiceStyle(tempos[i],i==tempo);
        timing.Text=Tempo.Budget[tempo]+" мс на поиск хода";
    }
    void UpdateFlip(){
        ((ActionButton)flip).Mark=black?"black":"white";
        flip.Text=black?"Снизу чёрные":"Снизу белые";
    }
    void TurnLabel(){turn.Text=!side.HasValue?"Ход · авто":side.Value?"Ход белых":"Ход чёрных";}
    void StopAuto(){
        if(!timer.Enabled)return;
        timer.Stop();generation++;arrow.Clear();fen.ReadOnly=busy;
        Task.Run((Action)Analysis.Stop);
        Switch(false);
        status.Text="Автоматический разбор выключен.";
    }
    void Toggle(object sender,EventArgs args){
        if(timer.Enabled){StopAuto();return;}
        if(busy)return;
        if(board.IsEmpty){
            if(tempo==0)Task.Run((Action)Analysis.WarmBullet);
            if(!SelectBoard()){
                if(tempo==0)Task.Run((Action)Analysis.Stop);
                return;
            }
        }
        if(IsDisposed || board.IsEmpty)return;
        if(!ValidArea()){status.Text="Выдели доску от 240 пикселей.";return;}
        watch.Restart();arrow.Clear();paused=false;recheck.Clear();fen.ReadOnly=true;
        Switch(true);
        status.Text="Слежу за доской…";
        state.Text="В режиме «Авто» твои фигуры снизу.";timer.Interval=Tempo.Settle[tempo];timer.Start();
    }
    bool InView(){
        if(watch.Active(board,this))return true;
        if(!paused){
            paused=true;watch.Reset();arrow.Clear();
            status.Text="Пауза · открой доску целиком.";
        }
        timer.Interval=850;
        return false;
    }
    readonly Recheck recheck=new Recheck();
    void RefreshAuto(){
        arrow.Clear();watch.Restart();reader.ResetGrid();paused=false;recheck.Clear();retried=false;
        status.Text="Проверяю позицию…";state.Text="";
        timer.Interval=Tempo.Settle[tempo];timer.Start();
    }
    void TickBoard(object sender,EventArgs args){
        if(busy || !timer.Enabled)return;
        try {
            if(!InView())return;
            paused=false;
            timer.Interval=Tempo.Poll[tempo];
            if(Control.MouseButtons!=MouseButtons.None && board.Contains(Cursor.Position)){
                arrow.Clear();watch.Reset();timer.Interval=Tempo.Settle[tempo];return;
            }
            watch.Sample(board);
            bool ready=watch.Ready(arrow.Visible?last:"",black);
            bool rested=unchecked(Environment.TickCount-lastRead)>=Reread;
            if(!ready){
                if(watch.Pending){
                    // Animation alone must not blink the arrow away.
                    if(!watch.Noisy){status.Text="Проверяю позицию…";state.Text="";arrow.Clear();}
                    timer.Interval=Tempo.Settle[tempo];
                    return;
                }
                if(!recheck.Due(Environment.TickCount) && !(unread && rested))return;
            }
            // Every read blinks the arrow, so a restless board is not read back to back.
            if(watch.Noisy && arrow.Visible && !rested){unread=true;return;}
            unread=false;lastRead=Environment.TickCount;
            bool forced=watch.Noisy,answered=arrow.Visible||arrow.Expired;
            string before=fen.Text;
            ReadPosition();
            recheck.Clear();
            // A restless board is re-read all the time: keep an unchanged answer.
            if(forced && answered && last.Length!=0 && fen.Text==before)return;
            if(reader.White==black){
                status.Text="Жду ход соперника…";
                recheck.Schedule(Environment.TickCount,false);return;
            }
            Analyze(null,EventArgs.Empty);
        } catch(ArgumentException ex){RetryBoard(ex.Message);}
          catch(Exception){
            watch.Dispose();watch.Reset();RetryBoard("Проверь выделение доски.");
            timer.Interval=recheck.Failures>=4?5000:600;
          }
    }
    void RetryBoard(string text){
        // One bad frame of an animated board is not a lost board.
        if(!watch.Noisy || recheck.Failures>0){arrow.Clear();last="";}
        reader.ResetGrid();
        recheck.Schedule(Environment.TickCount,true);
        if(recheck.Failures==1)lostSince=Environment.TickCount;
        // Effects and camera moves hide the board for a few seconds. The history is
        // still good then, so do not suggest selecting the board again.
        bool covered=timer.Enabled && reader.HasPosition && unchecked(Environment.TickCount-lostSince)<12000;
        state.Text=covered?"":"Очередь хода не определена.";
        status.Text=recheck.Failures==1?"Перечитываю доску…":covered?"Жду, пока доска освободится…":text;
        timer.Interval=recheck.Failures==1?150:Tempo.Poll[tempo];
    }
    async void Scan(object sender,EventArgs args) {
        if(busy)return;
        if(timer.Enabled){RefreshAuto();return;}
        if(board.IsEmpty){Pick(sender,args);return;}
        if(await CaptureBoard() && !IsDisposed)Analyze(sender,args);
    }
    bool ValidArea(){
        return board.Width>=240 && board.Width<=8192 && SystemInformation.VirtualScreen.Contains(board);
    }
    // Screenshots include our own arrow: take it out just while they are made.
    // Reading and median filtering happen afterwards, with the arrow back.
    Bitmap[] Shoot(int count){
        var frames=new Bitmap[count];
        bool shown=arrow.Visible;
        if(shown){arrow.Opacity=0;System.Threading.Thread.Sleep(35);}
        try {
            for(int i=0;i<count;i++){
                if(i>0)System.Threading.Thread.Sleep(50);
                frames[i]=new Bitmap(board.Width,board.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(frames[i]))g.CopyFromScreen(board.Location,Point.Empty,frames[i].Size);
            }
        } finally {if(shown)arrow.Opacity=Arrow.Alpha;}
        return frames;
    }
    Bitmap Grab(){return Shoot(1)[0];}
    // Several frames with moving effects filtered out.
    Bitmap Calm(int count){return BoardWatch.Median(Shoot(count));}
    string Recognise(string hint){
        reader.Cautious=timer.Enabled && watch.Noisy || !reader.HasPosition;
        try {
            // A re-check under a visible arrow takes one frame: the blink stays short.
            using(var image=timer.Enabled && watch.Noisy && !arrow.Visible?Calm(3):Grab())
                return reader.Read(image,side,hint);
        } catch(ArgumentException){}
        using(var image=Calm(5)){
            try {return reader.Read(image,side,hint);}
            catch(ArgumentException){
                // Give up the move history only after the failure has persisted.
                if(!timer.Enabled || recheck.Failures<3)throw;
                // Retry from current captures alone. Commit only a confirmed FEN.
                var fresh=new Reader{Flipped=reader.Flipped,Cautious=true};
                try {fresh.Read(image,side,hint);} catch(ArgumentException){}
                string value;
                using(var again=Calm(3))value=fresh.Read(again,side,hint);
                if(fresh.Flipped!=reader.Flipped)series.NewGame();
                reader=fresh;
                return value;
            }
        }
    }
    void ReadPosition(){
        string value;
        string hint=fen.TextLength==8?ChessGhost.Layout.FromRank(fen.Text):null;
        value=Recognise(hint);
        if(reader.NewGame){series.NewGame();last="";arrow.Clear();retried=false;}
        black=reader.Flipped;UpdateFlip();side=null;TurnLabel();
        if(fen.Text!=value){fen.Text=value;retried=false;}
        state.Text=reader.Message;
    }
    async Task<bool> CaptureBoard() {
        if(busy || board.IsEmpty)return false;
        busy=true;arrow.Clear();
        bool overlap=Bounds.IntersectsWith(board);
        try {
            if(!ValidArea())
                throw new ArgumentException("Выдели доску от 240 пикселей.");
            if(overlap)Opacity=0;
            await Task.Delay(85);
            if(IsDisposed)return false;
            ReadPosition();
            status.Text="Доска считана. Можно искать ход.";
            return true;
        } catch(ArgumentException ex) {
            status.Text=ex.Message;
            state.Text="Проверь рамку, ориентацию и очередь хода.";
            return false;
        } catch(Exception) {status.Text="Не удалось захватить доску.";}
        finally {busy=false;if(overlap && !IsDisposed)Opacity=1;}
        state.Text="Снимок отклонён. Проверь рамку и фигуры.";
        return false;
    }
    async void Pick(object sender,EventArgs args) {
        if(busy)return;
        bool resume=timer.Enabled;
        timer.Stop();
        bool selected=SelectBoard();
        if(resume && !IsDisposed)RefreshAuto();
        else if(selected && !IsDisposed)await CaptureBoard();
    }
    bool SelectBoard(){
        bool selected=false;
        arrow.Clear(); Hide();
        try {
            using (var picker=new BoardPicker()) {
                if (picker.ShowDialog()==DialogResult.OK) {
                    board=picker.Board;pick.Text="Доска   "+board.Width+" × "+board.Height;
                    reader.ResetGrid();selected=true;
                }
            }
        } finally {Show();}
        return selected;
    }
    void Display() {
        if (last.Length==0) return;
        if (!board.IsEmpty) arrow.Place(board,last,black,true);
        status.Text=last.Substring(0,2)+"  →  "+last.Substring(2,2)+(last.Length==5?" = "+last.Substring(4).ToUpperInvariant():"")+
            "     "+Strength.Grades[grade]+(board.IsEmpty?"":"   ·   10 с");
    }
    async void Analyze(object sender,EventArgs args) {
        if (busy) return;
        if(sender!=null && timer.Enabled){RefreshAuto();return;}
        if(fen.TextLength==8 && ChessGhost.Layout.FromRank(fen.Text)!=null){
            if(board.IsEmpty)status.Text="Выдели доску для анализа";
            else await CaptureBoard();
            return;
        }
        int started=generation;
        if (last.Length!=0) {Display(); return;}
        string pos=Analysis.Position(fen.Text);
        if(pos==null) {status.Text="Проверь FEN и сторону хода.";return;}
        busy=true; go.Enabled=pick.Enabled=turn.Enabled=scan.Enabled=flip.Enabled=false;fen.ReadOnly=true;status.Text="Ищу ход…";
        try {
            int selected=series.Resolve(level),mode=tempo;
            var job=Task.Run(()=>Analysis.Suggest(pos,selected,mode));
            if(await Task.WhenAny(job,Task.Delay(6500+Tempo.Budget[mode]))!=job){
                if(!IsDisposed && started==generation){
                    EngineError("Движок не ответил.");
                }
                return;
            }
            Choice suggestion=await job;
            retried=false;
            if (IsDisposed || started!=generation || Analysis.Position(fen.Text)!=pos) return;
            last=suggestion.Move;grade=suggestion.Grade;
            if(timer.Enabled){
                if(!InView())return;
                watch.Sample(board);
                bool held=Control.MouseButtons!=MouseButtons.None && board.Contains(Cursor.Position);
                bool moved=!held && watch.Changed("",black);
                if(held || moved && !watch.Noisy){
                    status.Text="Проверяю позицию…";watch.Reset();return;
                }
                // Pixels never stop on an animated board: compare positions instead.
                if(moved){
                    try {ReadPosition();} catch(ArgumentException){return;}
                    if(Analysis.Position(fen.Text)!=pos){
                        // The board moved on during the search: let the next tick take it from here.
                        status.Text="Проверяю позицию…";watch.Reset();return;
                    }
                }
            }
            if(last=="") status.Text="Нет допустимых ходов. Мат или пат."; else Display();
        } catch(Exception) {
            if(!IsDisposed && started==generation){
                EngineError("Ошибка Stockfish.");
            }
        }
        finally {busy=false;if(!IsDisposed){fen.ReadOnly=timer.Enabled;go.Enabled=pick.Enabled=turn.Enabled=scan.Enabled=flip.Enabled=true;}}
    }
    bool retried;
    void EngineError(string message){
        last="";arrow.Clear();
        if(!timer.Enabled){status.Text=message+" Нажми «Найти ход».";return;}
        if(!retried){retried=true;watch.Reset();status.Text=message+" Повторяю…";return;}
        recheck.EngineRetry(Environment.TickCount);
        status.Text=message+" Повтор через 30 с.";
    }
    protected override void Dispose(bool disposing) {
        if(disposing){timer.Dispose();watch.Dispose();arrow.Dispose();if(logo!=null)logo.Dispose();if(appIcon!=null)appIcon.Dispose();}
        base.Dispose(disposing);
    }
}
}




