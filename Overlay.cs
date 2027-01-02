using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ChessGhost {
public sealed class BoardPicker : Form {
    Point start;
    bool dragging;
    public Rectangle Board;
    public BoardPicker() {
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        Bounds=SystemInformation.VirtualScreen; TopMost=true; ShowInTaskbar=false;
        BackColor=Color.Black; Opacity=.42; Cursor=Cursors.Cross; DoubleBuffered=true;
    }
    protected override void OnKeyDown(KeyEventArgs e) {
        if(e.KeyCode==Keys.Escape) DialogResult=DialogResult.Cancel;
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if(e.Button!=MouseButtons.Left) {DialogResult=DialogResult.Cancel; return;}
        start=e.Location; dragging=true; Capture=true;
    }
    public static Rectangle Square(Point a, Point b) {
        int side=Math.Min(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
        return new Rectangle(a.X-(b.X<a.X?side:0),a.Y-(b.Y<a.Y?side:0),side,side);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if (!dragging) return;
        Board=Square(start,e.Location); Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        if (!dragging) return;
        dragging=false; Capture=false; Board=Square(start,e.Location);
        if (Board.Width<120) {DialogResult=DialogResult.Cancel; return;}
        Board=RectangleToScreen(Board); DialogResult=DialogResult.OK;
    }
    protected override void OnPaint(PaintEventArgs e) {
        if (!dragging) {
            using (var f=new Font("Segoe UI",14,FontStyle.Bold))
                foreach (Screen s in Screen.AllScreens) {
                    var q=RectangleToClient(s.WorkingArea);
                    e.Graphics.DrawString(Language.Text("Выдели доску от угла до угла     ·     Esc для отмены"),f,Brushes.White,q.Left+20,q.Top+18);
                }
            return;
        }
        e.Graphics.DrawRectangle(Pens.White,Board);
        for(int i=1;i<8;i++) {
            int n=(int)Math.Round(Board.Width*i/8f);
            e.Graphics.DrawLine(Pens.Aquamarine,Board.X+n,Board.Y,Board.X+n,Board.Bottom);
            e.Graphics.DrawLine(Pens.Aquamarine,Board.X,Board.Y+n,Board.Right,Board.Y+n);
        }
    }
}

public sealed class Arrow : Form {
    PointF[] polygon;
    readonly Timer expiry=new Timer {Interval=10000};
    public Arrow() {
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
        StartPosition=FormStartPosition.Manual; BackColor=TransparencyKey=Color.Fuchsia;
        Opacity=Alpha; DoubleBuffered=true;
        expiry.Tick+=delegate { Clear(); Expired=true; };
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {
        get {var p=base.CreateParams; p.ExStyle|=0x80000|0x20|0x8000000|0x80; return p;}
    }
    public static PointF Cell(string sq,float size,bool flipped) {
        float x=sq[0]-'a'+.5f,y='8'-sq[1]+.5f;
        return new PointF((flipped?8-x:x)*size/8,(flipped?8-y:y)*size/8);
    }
    public const double Alpha=.90;
    public bool Expired;
    public void Clear() {Expired=false; expiry.Stop(); Hide();}
    public void Place(Rectangle board,string move,bool flipped,bool show) {
        Clear();
        PointF a=Cell(move,board.Width,flipped),b=Cell(move.Substring(2),board.Width,flipped);
        float dx=b.X-a.X,dy=b.Y-a.Y,len=(float)Math.Sqrt(dx*dx+dy*dy);
        float u=board.Width/8f;
        polygon=new[]{new PointF(0,-.076f*u),new PointF(len-.34f*u,-.076f*u),
            new PointF(len-.34f*u,-.205f*u),new PointF(len+.055f*u,0),
            new PointF(len-.34f*u,.205f*u),new PointF(len-.34f*u,.076f*u),new PointF(0,.076f*u)};
        using(var m=new Matrix(dx/len,dy/len,-dy/len,dx/len,a.X,a.Y)) m.TransformPoints(polygon);
        Rectangle box;
        using(var path=new GraphicsPath()) {path.AddPolygon(polygon); box=Rectangle.Ceiling(path.GetBounds());}
        box.Inflate(6,6);
        for(int i=0;i<polygon.Length;i++) {polygon[i].X-=box.X;polygon[i].Y-=box.Y;}
        box.Offset(board.Location); Bounds=box;
        if(show) {Show();Invalidate();expiry.Start();}
    }
    protected override void OnPaint(PaintEventArgs e) {
        if (polygon==null) return;
        using(var brush=new SolidBrush(Color.FromArgb(0,239,193)))
        using(var pen=new Pen(Color.FromArgb(10,38,47),3) {LineJoin=LineJoin.Round}) {
            e.Graphics.FillPolygon(brush,polygon);
            e.Graphics.DrawPolygon(pen,polygon);
        }
    }
    protected override void Dispose(bool disposing) {if(disposing) expiry.Dispose(); base.Dispose(disposing);}
}
}
