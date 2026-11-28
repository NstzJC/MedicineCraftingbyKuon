// Build-time artwork. Coordinates are native inventory pixels, with the origin at top left.
// Fixed instrument details are drawn on the cabinet before the moving parts are composited.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

internal static class BakeMotion
{
    const double Turn = 2 * Math.PI;
    static readonly Color Ink = Rgb(0x251f30), Shadow = Rgb(0x32303e),
        Iron = Rgb(0x47525a), BlueIron = Rgb(0x52696b), Steel = Rgb(0x6e8584),
        Edge = Rgb(0x869999), GlassDark = Rgb(0x345756), Glass = Rgb(0x4f8b86),
        Teal = Rgb(0x6baea3), Glint = Rgb(0xa0c5b7), Paper = Rgb(0xded5b8),
        PaperEdge = Rgb(0xb7ad94), Purple = Rgb(0x736b82), Amber = Rgb(0xc0a372);
    static readonly Color[] CabinetPalette = { Rgb(0x241e2c), Rgb(0x2c2b39), Rgb(0x383a46),
        Rgb(0x394e53), Rgb(0x46545b), Rgb(0x5c6e72), Rgb(0x859997), Rgb(0x477d79), Rgb(0x61a69b) };

    // Source swatches are sampled from the painted panels before converting to the game's palette.
    static readonly Color[] SourceSwatches = { Rgb(0x21192b), Rgb(0x292535), Rgb(0x353746),
        Rgb(0x364c53), Rgb(0x465159), Rgb(0x607075), Rgb(0x8b9f9e), Rgb(0x428582), Rgb(0x55b6a8) };
    static Bitmap Copy(Bitmap src)
    {
        return src.Clone(new Rectangle(0,0,src.Width,src.Height),PixelFormat.Format32bppArgb);
    }

    static Color Rgb(int n) { return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255); }
    static int Dist(Color a, Color b) { int r=a.R-b.R,g=a.G-b.G,bl=a.B-b.B;return r*r+g*g+bl*bl; }
    static int Round(double v) { return (int)Math.Floor(v+0.5); }
    static double Clamp(double v) { return Math.Min(1,Math.Max(0,v)); }
    static double Ease(double t) { t=Clamp(t);return t*t*(3-2*t); }

    static void Box(Bitmap b,int x,int y,int w,int h,Color color)
    {
        for(int j=y;j<y+h;j++) for(int i=x;i<x+w;i++) b.SetPixel(i,j,color);
    }
    static void Line(Bitmap b,double x1,double y1,double x2,double y2,Color color)
    {
        int n=Math.Max(1,Round(Math.Max(Math.Abs(x2-x1),Math.Abs(y2-y1))));
        for(int i=0;i<=n;i++) b.SetPixel(Round(x1+(x2-x1)*i/n),Round(y1+(y2-y1)*i/n),color);
    }
    static void Oval(Bitmap b,double cx,double cy,double rx,double ry,Color color)
    {
        for(int y=(int)Math.Floor(cy-ry);y<=cy+ry;y++)
            for(int x=(int)Math.Floor(cx-rx);x<=cx+rx;x++)
                if(Math.Pow((x-cx)/rx,2)+Math.Pow((y-cy)/ry,2)<=1) b.SetPixel(x,y,color);
    }
    static Bitmap Housing(string path)
    {
        var b=new Bitmap(path);
        for(int y=0;y<b.Height;y++) for(int x=0;x<b.Width;x++)
        {
            var p=b.GetPixel(x,y);
            b.SetPixel(x,y,p.A<144 ? Color.FromArgb(0,0,0,0) : CabinetPalette[Enumerable.Range(0,SourceSwatches.Length).OrderBy(i=>Dist(SourceSwatches[i],p)).First()]);
        }
        Box(b,7,12,13,1,CabinetPalette[3]);
        Box(b,9,28,10,1,CabinetPalette[2]);

        // The two hinge barrels share a top-left light and sit in recessed collars.
        foreach(int x in new[]{14,23})
        {
            Box(b,x,2,3,1,Edge);
            Box(b,x+3,3,1,4,CabinetPalette[4]);
            Box(b,x,7,4,1,CabinetPalette[3]);
        }
        // Fold-down lid handle: two feet sit forward of the raised grip.
        Box(b,37,6,13,1,Steel);
        Box(b,37,7,13,1,CabinetPalette[3]);
        Line(b,37,7,36,8,CabinetPalette[4]);
        Line(b,49,7,48,8,CabinetPalette[4]);
        Box(b,35,9,3,1,CabinetPalette[3]);
        Box(b,47,9,3,1,CabinetPalette[3]);

        // A small amber caution triangle stamped into the rail above the rotor.
        b.SetPixel(31,12,Amber);
        Box(b,30,13,3,2,Amber);
        Box(b,29,15,5,1,Amber);
        Box(b,31,13,1,2,Shadow);

        // Knurled selector below the scope, with a pale pointer and three scale ticks.
        b.SetPixel(9,32,Steel);
        b.SetPixel(12,30,Edge);
        b.SetPixel(15,32,Steel);
        Oval(b,12,36,4,4,Shadow);
        Oval(b,12,35.5,3.2,3,Steel);
        Oval(b,12,36,2.4,2.3,Iron);
        Line(b,12,36,13,34,PaperEdge);
        b.SetPixel(10,35,Edge);

        // Recessed motor vents and the bent metal latch below the rim.
        Box(b,27,39,10,4,CabinetPalette[1]);
        for(int x=28;x<=34;x+=3)
        {
            Line(b,x,41,x+1,39,CabinetPalette[4]);
            b.SetPixel(x+1,39,BlueIron);
        }
        Box(b,28,42,8,1,CabinetPalette[3]);
        Box(b,41,39,6,1,Shadow);
        Box(b,41,40,6,1,Edge);
        Box(b,42,41,4,2,BlueIron);
        Box(b,42,43,4,1,Shadow);
        return b;
    }

    const double AxisX=43, AxisY=28.2, OrbitX=12.4, OrbitY=4.0;
    sealed class Socket
    {
        internal readonly double X,Y,Depth,Side;
        internal readonly int Number;
        internal Socket(int index,double angle)
        {
            Number=index;Side=Math.Cos(angle);Depth=Math.Sin(angle);
            X=AxisX+OrbitX*Side;Y=AxisY+OrbitY*Depth;
        }
    }
    static void Tube(Bitmap b,Socket s,double speed)
    {
        double footX=s.X, footY=s.Y;
        // The swinging bucket opens outward at speed. The glass has a vertical front and a stationary light.
        double capX=footX+s.Side*(0.35+1.65*speed);
        double capY=footY-5.3+1.45*speed+s.Depth*(0.4+0.9*speed);
        Oval(b,footX,footY+0.3,3.2,1.65,Ink);
        int top=Round(capY),bottom=Round(footY);
        for(int y=bottom;y>=top;y--)
        {
            double t=(double)(bottom-y)/Math.Max(1,bottom-top);
            int x=Round(footX+(capX-footX)*t);
            if(y==bottom){Box(b,x-1,y,3,1,GlassDark);continue;}
            Box(b,x-2,y,5,1,Ink);
            Box(b,x-1,y,3,1,GlassDark);
            b.SetPixel(x,y,Glass);
            b.SetPixel(x-1,y,y<=top+2?Glint:Teal);
        }
        int cx=Round(capX),cy=Round(capY);
        Box(b,cx-2,cy-1,5,2,Ink);
        Box(b,cx-1,cy-2,3,1,Ink);
        Box(b,cx-1,cy-1,3,1,s.Number==0?PaperEdge:Teal);
        Box(b,cx-1,cy,3,1,s.Number==0?Steel:Glass);
        b.SetPixel(cx-1,cy-1,s.Number==0?Paper:Glint);
    }

    static void Arc(Bitmap b,double start,double end,double rx,double ry,double dy,Color color)
    {
        double x=AxisX+Math.Cos(start)*rx, y=AxisY+dy+Math.Sin(start)*ry;
        for(int i=1;i<=8;i++)
        {
            double a=start+(end-start)*i/8,xx=AxisX+Math.Cos(a)*rx,yy=AxisY+dy+Math.Sin(a)*ry;
            Line(b,x,y,xx,yy,color);x=xx;y=yy;
        }
    }
    static Bitmap Rotor(Bitmap housing,int frame)
    {
        var b=Copy(housing);
        double t=Clamp((frame-2)/50.0);
        // Smooth angular velocity starts and ends at zero. The rotor makes two complete turns.
        double angle=Turn*(2*(t-Math.Sin(Turn*t)/Turn))+Math.PI/16;
        double speed=(1-Math.Cos(Turn*t))/2;
        // The inset lamp warms with motor speed; keep the bezel dark at every phase.
        Color lamp=speed<0.28 ? CabinetPalette[5] : speed<0.70 ? Rgb(0x967653) : Amber;
        Box(b,18,33,2,2,lamp);
        if(speed>=0.70) b.SetPixel(18,33,Paper);
        // Recessed 12 x 9 phosphor display on the instrument tower. The trace follows the rotor.
        Box(b,8,13,12,9,Ink);
        Box(b,9,14,10,7,GlassDark);
        Box(b,9,14,10,1,BlueIron);
        for(int x=10;x<=17;x+=3) b.SetPixel(x,20,Glass);
        int lastY=18;
        for(int x=9;x<=18;x++)
        {
            double phase=(x-9)/8.0*Turn-angle;
            int y=18-Round(2*speed*Math.Sin(phase));
            if(x>9) Line(b,x-1,lastY,x,y,Teal);
            lastY=y;
        }
        b.SetPixel(18,lastY,Glint);
        var holders=Enumerable.Range(0,6).Select(i=>new Socket(i,angle+i*Turn/6)).OrderBy(s=>s.Depth).ToArray();

        Oval(b,AxisX,AxisY+1.0,15.1,5.25,Ink);
        Oval(b,AxisX,AxisY+0.4,15,4.95,Iron);
        Oval(b,AxisX,AxisY-0.4,14.6,4.55,BlueIron);
        Oval(b,AxisX,AxisY-0.4,10.3,3.1,Iron);
        foreach(var s in holders) Line(b,AxisX,AxisY,s.X,s.Y,s.Number==0?Edge:Steel);

        if(speed>0.48)
        {
            // Only the moving cap track gets trails. The lip, spindle and tower never smear.
            foreach(var s in holders)
            {
                double a=angle+s.Number*Turn/6;
                Arc(b,a-0.57*speed,a-0.12,OrbitX+1.6*speed,OrbitY+0.8*speed,-4.8,GlassDark);
                if(speed>0.72)
                    Arc(b,a-0.39*speed,a-0.14,OrbitX+1.6*speed,OrbitY+0.8*speed,-5.7,
                        s.Number==0?Steel:Glass);
            }
        }
        foreach(var s in holders.Where(v=>v.Depth<0)) Tube(b,s,speed);
        Oval(b,AxisX,AxisY-0.2,4.35,2.7,Ink);
        Oval(b,AxisX,AxisY-1.4,3.85,2.2,BlueIron);
        Oval(b,AxisX,AxisY-2.6,3.25,1.6,Edge);
        Line(b,AxisX-1.45*Math.Cos(angle),AxisY-2.5-0.65*Math.Sin(angle),
               AxisX+1.45*Math.Cos(angle),AxisY-2.5+0.65*Math.Sin(angle),Shadow);
        foreach(var s in holders.Where(v=>v.Depth>=0)) Tube(b,s,speed);
        // Front wall occludes the lower portions of buckets.
        for(int y=31;y<=36;y++) for(int x=23;x<=61;x++)
        {
            var p=housing.GetPixel(x,y);
            if(p.ToArgb()!=CabinetPalette[0].ToArgb()) b.SetPixel(x,y,p);
        }
        // Tachometer bar in the existing display. Three segments build with actual shaft speed.
        if(frame>0 && frame<55)
        {
            for(int i=0;i<3;i++)
                Box(b,10+i*3,26,2,2,i < Math.Ceiling(speed*3) ? Glint : Glass);
        }
        return b;
    }

    // The lift takes the rack up from behind the sill. Its front face is the clipping edge.
    static void Vial(Bitmap b, int x, int baseY, Color liquid, Color cap)
    {
        Box(b, x, baseY - 5, 5, 5, Ink);
        Box(b, x + 1, baseY - 4, 3, 3, Glass);
        Box(b, x + 1, baseY - 3, 3, 2, liquid);
        Box(b, x + 1, baseY - 4, 1, 2, Glint);
        Box(b, x + 1, baseY - 6, 3, 1, cap);
    }

    static Bitmap Certificate(Bitmap housing, int frame)
    {
        var b = Copy(housing);
        // Group the roof vents into punched slots, with a stamped serial plate on the lower plinth.
        Color enamel = Rgb(0xad9b86);
        Box(b, 19, 5, 12, 2, enamel);
        for (int x = 20; x <= 29; x += 3) Box(b, x, 5, 1, 2, Shadow);
        Box(b, 7, 41, 7, 2, PaperEdge);
        for (int x = 8; x <= 12; x += 2) b.SetPixel(x, 42, Iron);
        // The shielded window has a linear encoder along its upper guide.
        Color chamber = Rgb(0x22373c), backWall = Rgb(0x2e4b4d);
        Box(b, 7, 16, 23, 10, chamber);
        Box(b, 7, 26, 23, 3, backWall);
        for (int y = 20; y <= 25; y += 2) Box(b, 7, y, y == 24 ? 3 : 2, 1, BlueIron);
        Box(b, 7, 16, 23, 1, BlueIron);
        for (int x = 8; x < 30; x += 4) b.SetPixel(x, 16, Steel);
        Line(b, 6, 27, 8, 25, GlassDark);
        Line(b, 27, 25, 30, 28, GlassDark);

        double lift = Ease((frame - 2) / 11.0) * (1 - Ease((frame - 32) / 12.0));
        int rackY = 37 - Round(10 * lift);
        Vial(b, 10, rackY, Rgb(0xa47d64), PaperEdge);
        Vial(b, 17, rackY, Teal, Edge);
        Vial(b, 24, rackY, Purple, PaperEdge);
        Box(b, 9, rackY - 1, 21, 2, Iron);
        Box(b, 9, rackY - 1, 20, 1, Edge);
        for (int x = 11; x <= 25; x += 7) Box(b, x, rackY - 1, 2, 1, Shadow);
        // The drawer fascia and lower window surround occlude the rack below y=28.
        for (int y = 29; y <= 38; y++)
            for (int x = 9; x <= 30; x++) b.SetPixel(x, y, housing.GetPixel(x, y));
        // An interlock indicator set into the drawer lip.
        Box(b, 27, 35, 3, 1, frame >= 5 && frame <= 40 ? Amber : Steel);

        double travel = Ease((frame - 12) / 16.0) * (1 - Ease((frame - 31) / 13.0));
        int head = 8 + Round(20 * travel);
        Box(b, head - 2, 16, 5, 2, Shadow);
        Box(b, head - 1, 16, 3, 1, Edge);
        Box(b, head - 1, 18, 3, 1, Glass);
        bool scanning = frame >= 13 && frame <= 28;
        if (scanning)
        {
            b.SetPixel(head, 18, Paper);
            for (int y = 19; y <= 27; y++)
            {
                // The thin scan stripe is brightest where it strikes the glass or the rack.
                var material = b.GetPixel(head, y);
                b.SetPixel(head, y, material.G > 95 ? Glint : Glass);
            }
            b.SetPixel(head, 27, Teal);
        }

        // Amber interlock while the rack moves; the controller shows scan progress, then acceptance.
        if (frame >= 3 && frame < 42)
        {
            Box(b, 40, 4, 3, 2, Amber);
            b.SetPixel(40, 4, Paper);
        }
        Box(b, 37, 16, 7, 4, backWall);
        if (frame >= 29 && frame < 40)
        {
            Line(b, 38, 17, 40, 19, Glint);
            Line(b, 40, 19, 43, 16, Glint);
        }
        else
        {
            Box(b, 37, 19, 7, 1, Glass);
            int bars = 1 + Round(3 * travel);
            for (int i = 0; i < bars; i++)
                Box(b, 37 + i * 2, 18 - i, 1, i + 1, Teal);
        }
        return b;
    }

    static void Sheet(string path,int count,Func<int,Bitmap> draw, string still=null)
    {
        using(var first=draw(0))using(var atlas=new Bitmap(first.Width*8,first.Height*((count+7)/8),PixelFormat.Format32bppArgb))
        {
            if(still!=null)first.Save(still,ImageFormat.Png);
            for(int i=0;i<count;i++) using(var frame=draw(i))
                for(int y=0;y<frame.Height;y++) for(int x=0;x<frame.Width;x++)
                    atlas.SetPixel((i%8)*frame.Width+x,(i/8)*frame.Height+y,frame.GetPixel(x,y));
            atlas.Save(path,ImageFormat.Png);
        }
    }
    public static void Main(string[] args)
    {
        string art=args[0],items=args[1];
        using(var housing=Housing(Path.Combine(art,"housing.png")))
            Sheet(Path.Combine(items,"pe_centrifuge_cycle_v2.png"),56,f=>Rotor(housing,f),Path.Combine(items,"pe_centrifuge.png"));
        using(var cert=new Bitmap(Path.Combine(art,"pe_labeler_2026_11_08.png")))
            Sheet(Path.Combine(items,"pe_labeler_2026_11_08_cycle_v2.png"),48,f=>Certificate(cert,f),Path.Combine(items,"pe_labeler_2026_11_08.png"));
    }
}
