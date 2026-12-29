using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class MakeIcon {
 static void Main(){
  int[] sizes={16,20,24,32,40,48,64,128,256};
  using(var file=new BinaryWriter(File.Create("Stand.ico"))){
   file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
   int offset=6+16*sizes.Length;
   foreach(int n in sizes) using(var b=new Bitmap(n,n)) using(var g=Graphics.FromImage(b)) using(var m=new MemoryStream()){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/64f,n/64f);
    GraphicsPath p=new GraphicsPath();
    p.AddArc(0,0,32,32,180,90);p.AddArc(32,0,32,32,270,90);p.AddArc(32,32,32,32,0,90);p.AddArc(0,32,32,32,90,90);p.CloseFigure();
    g.FillPath(new SolidBrush(Color.FromArgb(16,120,100)),p);
    g.FillEllipse(new SolidBrush(Color.FromArgb(255,217,119)),31,7,13,13);
    using(var pen=new Pen(Color.White,6f)){
     pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
     g.DrawLines(pen,new Point[]{new Point(14,33),new Point(22,25),new Point(33,24),new Point(42,34),new Point(51,29)});
     g.DrawLines(pen,new Point[]{new Point(33,24),new Point(29,38),new Point(40,45),new Point(44,54)});
     g.DrawLines(pen,new Point[]{new Point(29,38),new Point(23,48),new Point(14,52)});
    }
    b.Save(m,ImageFormat.Png);byte[] data=m.ToArray();
    file.Write((byte)n);file.Write((byte)n);file.Write((short)0);file.Write((short)1);file.Write((short)32);file.Write(data.Length);file.Write(offset);
    long pos=file.BaseStream.Position;file.BaseStream.Position=offset;file.Write(data);file.BaseStream.Position=pos;offset+=data.Length;
   }
  }
 }
}
