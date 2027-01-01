using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ChessGhost {
// Deadlines use a monotonic 32-bit tick count, including across wraparound.
internal sealed class Recheck {
    int due;
    bool armed;
    public int Failures {get;private set;}
    public void Clear(){armed=false;Failures=0;}
    public bool Due(int now){return armed && unchecked(now-due)>=0;}
    public void EngineRetry(int now){due=unchecked(now+30000);armed=true;Failures=0;}
    public void Schedule(int now,bool failed){
        Failures=failed?Math.Min(Failures+1,4):0;
        int delay=Failures==1?150:Failures==2?600:Failures==3?1800:5000;
        due=unchecked(now+delay);armed=true;
    }
}
internal sealed class BoardWatch : IDisposable {
    const int N=96;
    IntPtr memory, bitmap, original, pixels;
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {
        public int size,width,height;
        public short planes,bpp;
        public int compression,bytes,xDpi,yDpi,colors,important;
    }
    int[] baseline=new int[N*N], current=new int[N*N];
    bool known, settling;
    IntPtr owner;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr src);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapHeader info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int a,int b,int c,int d,int rop);
    static IntPtr Root(int x,int y){return GetAncestor(WindowFromPoint(new Point(x,y)),2);}
    public bool Active(Rectangle b,Form panel){
        if(panel.WindowState!=FormWindowState.Minimized && panel.Bounds.IntersectsWith(b))return false;
        IntPtr front=GetForegroundWindow();
        if(owner!=IntPtr.Zero && front!=owner && !IsWindow(owner))Restart();
        if(owner!=IntPtr.Zero && front!=owner && front!=panel.Handle)return false;
        int inset=Math.Max(6,b.Width/32);
        IntPtr h=Root(b.Left+inset,b.Top+inset);
        if(h==IntPtr.Zero || h==panel.Handle || (owner!=IntPtr.Zero && h!=owner) ||
            (front!=panel.Handle && front!=h) || Root(b.Right-1-inset,b.Bottom-1-inset)!=h)return false;
        owner=h;
        return true;
    }
    public void Restart(){owner=IntPtr.Zero;Reset();}
    public void Reset(){known=settling=false;}
    public bool Pending {get{return !known || settling;}}
    public void Sample(Rectangle b){
        IntPtr src=GetDC(IntPtr.Zero);
        if(src==IntPtr.Zero)throw new InvalidOperationException();
        try {SampleFrom(src,b);} finally {ReleaseDC(IntPtr.Zero,src);}
    }
    // Reuse a top-down DIB so polling never allocates a GDI+ image or a screen-sized buffer.
    internal void SampleFrom(IntPtr src,Rectangle b){
        if(memory==IntPtr.Zero){
            var info=new BitmapHeader{size=40,width=N,height=-N,planes=1,bpp=32};
            memory=CreateCompatibleDC(src);
            bitmap=CreateDIBSection(src,ref info,0,out pixels,IntPtr.Zero,0);
            if(memory==IntPtr.Zero || bitmap==IntPtr.Zero || pixels==IntPtr.Zero ||
               (original=SelectObject(memory,bitmap))==IntPtr.Zero || SetStretchBltMode(memory,3)==0){
                Dispose();throw new InvalidOperationException();
            }
        }
        if(!StretchBlt(memory,0,0,N,N,src,b.Left,b.Top,b.Width,b.Height,0xCC0020) || !GdiFlush())
            throw new InvalidOperationException();
        Marshal.Copy(pixels,current,0,current.Length);
    }
    internal void Load(Bitmap img){
        var bits=img.LockBits(new Rectangle(0,0,N,N),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try {Marshal.Copy(bits.Scan0,current,0,current.Length);}
        finally {img.UnlockBits(bits);}
    }
    // Compare against a clean frame, omitting only the footprint of our own arrow.
    public bool Changed(string arrow,bool black){
        if(!known)return true;
        PointF a=PointF.Empty,b=PointF.Empty;
        if(arrow.Length>0){a=Arrow.Cell(arrow,N,black);b=Arrow.Cell(arrow.Substring(2),N,black);}
        float dx=b.X-a.X,dy=b.Y-a.Y,len=dx*dx+dy*dy;
        double head=len==0?0:1-5/Math.Sqrt(len);
        int differences=0;
        for(int i=0;i<current.Length;i++){
            if(((baseline[i]^current[i])&0xf8f8f8)==0)continue;
            if(len>0){
                float x=i%N-a.X,y=i/N-a.Y,t=Math.Max(0,Math.Min(1,(x*dx+y*dy)/len));
                x-=t*dx;y-=t*dy;
                if(x*x+y*y<= (t>head?16:6.25))continue;
            }
            if(++differences>=10)return true;
        }
        return false;
    }
    // First change arms a shorter second check so animation frames are discarded.
    public bool Ready(string arrow,bool black){
        if(Changed(arrow,black)){
            var tmp=baseline;baseline=current;current=tmp;
            known=settling=true;return false;
        }
        bool ready=settling;settling=false;return ready;
    }
    public void Dispose(){
        if(original!=IntPtr.Zero)SelectObject(memory,original);
        if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
        if(memory!=IntPtr.Zero)DeleteDC(memory);
        original=memory=bitmap=pixels=IntPtr.Zero;
    }
}
}

