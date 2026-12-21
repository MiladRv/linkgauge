using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class MakeIcon {
 static void Main(string[] args){
  int[] sizes={16,20,24,32,40,48,64,96,128,256};
  using(var f=new BinaryWriter(File.Create(args[0]))){
   f.Write((short)0);f.Write((short)1);f.Write((short)sizes.Length);
   int pos=6+16*sizes.Length;
   foreach(int n in sizes){
    using(var b=new Bitmap(n,n))using(var g=Graphics.FromImage(b))using(var buf=new MemoryStream()){
     g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/42f,n/42f);
     var path=new GraphicsPath();
     path.AddArc(1,1,21,21,180,90);path.AddArc(20,1,21,21,270,90);path.AddArc(20,20,21,21,0,90);path.AddArc(1,20,21,21,90,90);path.CloseFigure();
     g.FillPath(new SolidBrush(Color.FromArgb(185,245,116)),path);
     var p=new Pen(Color.FromArgb(19,32,15),n<25?3.6f:3f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
     g.DrawLines(p,new Point[]{new Point(9,30),new Point(9,17),new Point(21,8),new Point(33,17),new Point(33,30)});
     g.DrawLines(p,new Point[]{new Point(9,25),new Point(16,25),new Point(19,19),new Point(23,30),new Point(26,25),new Point(33,25)});
     b.Save(buf,ImageFormat.Png);
     f.Write((byte)n);f.Write((byte)n);f.Write((short)0);f.Write((short)1);f.Write((short)32);f.Write((int)buf.Length);f.Write(pos);
     long here=f.BaseStream.Position;f.BaseStream.Position=pos;f.Write(buf.ToArray());pos+=(int)buf.Length;f.BaseStream.Position=here;
    }
   }
  }
 }
}
