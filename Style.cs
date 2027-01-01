using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ChessGhost {
internal static class Ui {
    public static readonly Color Canvas=Color.FromArgb(15,20,32), Tile=Color.FromArgb(30,40,59),
        Line=Color.FromArgb(48,61,84), Text=Color.FromArgb(241,246,255), Muted=Color.FromArgb(161,178,204),
        Accent=Color.FromArgb(133,195,255), Blue=Color.FromArgb(48,110,239),
        Track=Color.FromArgb(22,30,46), Active=Color.FromArgb(32,64,114), Edge=Color.FromArgb(73,134,221),
        Field=Color.FromArgb(10,16,28), Notice=Color.FromArgb(22,37,61);
    public static GraphicsPath Round(RectangleF r,float radius) {
        float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        var p=new GraphicsPath();
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    public static void Fill(Graphics g,RectangleF r,float radius,Color bg,Color edge) {
        r.Width--;r.Height--;
        using(var path=Round(r,radius))
        using(var b=new SolidBrush(bg)){
            g.FillPath(b,path);
            if(!edge.IsEmpty)using(var pen=new Pen(edge))g.DrawPath(pen,path);
        }
    }
    public static void Mark(Graphics g,string type,float x,float y,float s,Color c) {
        var state=g.Save();
        g.TranslateTransform(x,y);g.ScaleTransform(s,s);
        using(var p=new Pen(c,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var b=new SolidBrush(c)){
            switch(type) {
            case "target":
                for(int i=0;i<4;i++){g.DrawLines(p,new[]{new Point(3,7),new Point(3,3),new Point(7,3)});g.TranslateTransform(20,0);g.RotateTransform(90);}
                g.FillRectangle(b,8,8,4,4);break;
            case "search":
                g.DrawEllipse(p,2,2,12,12);g.DrawLine(p,13,13,18,18);break;
            case "white":case "black":
                g.FillEllipse(type=="white"?Brushes.White:Brushes.Black,3,3,14,14);g.DrawEllipse(p,3,3,14,14);break;
            case "turn":
                g.DrawLines(p,new[]{new Point(3,6),new Point(17,6),new Point(14,3)});
                g.DrawLines(p,new[]{new Point(17,14),new Point(3,14),new Point(6,17)});break;
            case "bolt":
                g.FillPolygon(b,new[]{new Point(12,0),new Point(3,12),new Point(9,12),new Point(8,20),new Point(18,7),new Point(11,7)});break;
            case "watch":
                g.DrawEllipse(p,3,5,14,14);g.DrawLine(p,10,12,13,9);g.DrawLine(p,8,1,12,1);g.DrawLine(p,10,1,10,4);g.DrawLine(p,15,6,17,4);break;
            case "clock":
                g.DrawEllipse(p,2,2,16,16);g.DrawLines(p,new[]{new Point(10,5),new Point(10,10),new Point(14,12)});break;
            case "out":
                g.DrawLines(p,new[]{new Point(9,3),new Point(17,3),new Point(17,11)});g.DrawLine(p,7,13,17,3);
                g.DrawLines(p,new[]{new Point(5,5),new Point(3,5),new Point(3,17),new Point(15,17),new Point(15,14)});break;
            case "hide":
                g.DrawLine(p,2,2,18,18);g.DrawBezier(p,2,10,4,7,4,7,6,6);g.DrawBezier(p,2,10,6,15,9,17,14,14);
                g.DrawBezier(p,9,5,12,4,16,7,18,10);g.DrawLine(p,18,10,16,12);break;
            case "info":
                g.DrawEllipse(p,2,2,16,16);g.DrawLine(p,10,9,10,14);g.FillEllipse(b,8.85f,5.2f,2.3f,2.3f);break;
            case "reset":
                g.DrawArc(p,3,3,14,14,190,300);g.DrawLines(p,new[]{new Point(3,3),new Point(3,9),new Point(8,9)});break;
            }
        }
        g.Restore(state);
    }
}
// Keep the source caption so even transient status messages can be relocalized.
internal sealed class LocalLabel:Label {
    public override string Text {get{return base.Text;} set{Tag=value;base.Text=Language.Text(value);}}
}
internal sealed class ActionButton:Button {
    public override string Text {get{return base.Text;} set{Tag=value;base.Text=Language.Text(value);}}
    public string Mark,Kind;
    public bool Chosen;
    public float ScaleUnit;
    bool hover,down,keyboard;
    public ActionButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){down=true;keyboard=false;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnGotFocus(EventArgs e){keyboard=ShowFocusCues;Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){keyboard=false;Invalidate();base.OnLostFocus(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
        float s=ScaleUnit;
        bool link=Kind=="link",seg=Kind=="seg",toggle=Kind=="toggle",primary=Kind=="primary";
        Color bg=primary?Ui.Blue:seg?(Chosen?Ui.Active:Ui.Track):link||toggle?BackColor:Ui.Tile;
        Color fg=link?Ui.Accent:seg?(Chosen?Color.White:Ui.Muted):Ui.Text;
        Color edge=seg?(Chosen?Ui.Edge:Color.Empty):primary||link||toggle?Color.Empty:Ui.Line;
        if(!Enabled){fg=Ui.Muted;bg=Ui.Track;}
        else if(hover){
            if(link||toggle)fg=Color.White;
            else if(!primary)bg=Color.FromArgb(bg.R+(down?4:11),bg.G+(down?6:15),bg.B+(down?10:21));
        }
        if(Focused && keyboard)edge=Ui.Accent;
        if(primary && Enabled){
            using(var path=Ui.Round(new RectangleF(0,0,Width-1,Height-1),9*s))
            using(var brush=new LinearGradientBrush(ClientRectangle,hover?Color.FromArgb(69,147,255):Color.FromArgb(45,133,255),down?Color.FromArgb(31,80,209):Color.FromArgb(48,91,224),14f)){
                g.FillPath(brush,path);using(var p=new Pen(edge.IsEmpty?Ui.Edge:edge))g.DrawPath(p,path);
            }
        }else Ui.Fill(g,ClientRectangle,seg?7*s:9*s,bg,edge);
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
        var area=ClientRectangle;
        if(toggle){
            float tx=Width-40*s,ty=(Height-22*s)/2;
            Ui.Fill(g,new RectangleF(tx,ty,40*s,22*s),11*s,Chosen?Ui.Blue:hover?Ui.Line:Color.FromArgb(60,73,95),Color.Empty);
            g.FillEllipse(Brushes.White,tx+(Chosen?20:3)*s,ty+3*s,15.5f*s,15.5f*s);
            area.Width-=(int)(48*s);flags|=TextFormatFlags.Right;
        }else if(!String.IsNullOrEmpty(Mark)){
            int pad=(int)(24*s), w=TextRenderer.MeasureText(g,Text,Font,new Size(2048,128),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width;
            int x=Math.Max(3,(Width-pad-w)/2);
            Ui.Mark(g,Mark,x,(Height-17*s)/2,0.85f*s,seg&&Chosen?Ui.Accent:fg);
            area.X=x+pad;area.Width=Width-area.X-2;
        }else flags|=TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g,Text,Font,area,fg,flags);
    }
}
}


