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
    int since;
    // Longest wait for a still frame before reading an animated board anyway.
    const int Patience=450;
    public bool Noisy {get;private set;}
    // One still frame between two animation frames does not make a board calm.
    const int Calm=3000;
    int restless;
    IntPtr owner;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window,out int process);
    // Showing the arrow can focus it while the panel is in front.
    static bool Ours(IntPtr window){
        int process;GetWindowThreadProcessId(window,out process);
        using(var self=System.Diagnostics.Process.GetCurrentProcess())return process==self.Id;
    }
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
        bool mine=front==panel.Handle || Ours(front);
        if(owner!=IntPtr.Zero && front!=owner && !mine)return false;
        int inset=Math.Max(6,b.Width/32);
        IntPtr h=Root(b.Left+inset,b.Top+inset);
        if(h==IntPtr.Zero || h==panel.Handle || (owner!=IntPtr.Zero && h!=owner) ||
            (!mine && front!=h) || Root(b.Right-1-inset,b.Bottom-1-inset)!=h)return false;
        owner=h;
        return true;
    }
    public void Restart(){owner=IntPtr.Zero;Reset();}
    public void Reset(){known=settling=Noisy=false;}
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
        // Count per square: drifting particles and faint shimmer add up across
        // the whole board, while a moved piece repaints a good part of a square.
        var differences=new int[64];
        for(int i=0;i<current.Length;i++){
            if(!Differs(baseline[i],current[i]))continue;
            if(len>0){
                float x=i%N-a.X,y=i/N-a.Y,t=Math.Max(0,Math.Min(1,(x*dx+y*dy)/len));
                x-=t*dx;y-=t*dy;
                if(x*x+y*y<= (t>head?16:6.25))continue;
            }
            if(++differences[i/N/(N/8)*8+i%N/(N/8)]>=12)return true;
        }
        return false;
    }
    static bool Differs(int a,int b){
        return Math.Abs((a&255)-(b&255))>16 || Math.Abs((a>>8&255)-(b>>8&255))>16 ||
            Math.Abs((a>>16&255)-(b>>16&255))>16;
    }
    // First change arms a shorter second check so animation frames are discarded.
    // A board that never holds still is read anyway, marked as Noisy.
    public bool Ready(string arrow,bool black){return Ready(arrow,black,Environment.TickCount);}
    internal bool Ready(string arrow,bool black,int now){
        if(Changed(arrow,black)){
            var tmp=baseline;baseline=current;current=tmp;
            if(!settling)since=now;
            known=settling=true;
            if(Noisy)restless=now;
            if(unchecked(now-since)<Patience)return false;
            since=restless=now;Noisy=true;return true;
        }
        bool ready=settling;settling=false;
        if(Noisy && unchecked(now-restless)>=Calm)Noisy=false;
        return ready;
    }
    // Per-channel median of several captures. Moving particles and pulses cover a
    // point in only some frames, so they drop out. Disposes the inputs.
    internal static Bitmap Median(Bitmap[] frames){
        int w=frames[0].Width,h=frames[0].Height,n=frames.Length;
        var source=new int[n][];
        for(int f=0;f<n;f++){
            source[f]=new int[w*h];
            var bits=frames[f].LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try {Marshal.Copy(bits.Scan0,source[f],0,w*h);}
            finally {frames[f].UnlockBits(bits);frames[f].Dispose();}
        }
        var result=new int[w*h];
        var v=new int[n];
        for(int i=0;i<result.Length;i++){
            int first=source[0][i],f=1;
            while(f<n && source[f][i]==first)f++;
            if(f==n){result[i]=first;continue;}
            for(int shift=0;shift<24;shift+=8){
                for(f=0;f<n;f++)v[f]=source[f][i]>>shift&255;
                Array.Sort(v);
                result[i]|=v[n/2]<<shift;
            }
        }
        var image=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        var target=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
        try {Marshal.Copy(result,0,target.Scan0,result.Length);}
        finally {image.UnlockBits(target);}
        return image;
    }
    public void Dispose(){
        if(original!=IntPtr.Zero)SelectObject(memory,original);
        if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
        if(memory!=IntPtr.Zero)DeleteDC(memory);
        original=memory=bitmap=pixels=IntPtr.Zero;
    }
}
}

