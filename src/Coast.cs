using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Original low-resolution coastline for the Emerald library cover.
internal static class Coast {
 static Color C(int hex){return Color.FromArgb(255,(hex>>16)&255,(hex>>8)&255,hex&255);}
 static Color Blend(Color a,Color b,double t){
  return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
 }
 internal static Bitmap Draw(){
  var b=new Bitmap(336,124);
  var rand=new Random(91);
  using(var g=Graphics.FromImage(b)){
   Action<int,int,int,int,int> box=(x,y,w,h,c)=>{using(var br=new SolidBrush(C(c)))g.FillRectangle(br,x,y,w,h);};
   Action<int,int,int,int,int> line=(x,y,u,v,c)=>{using(var p=new Pen(C(c)))g.DrawLine(p,x,y,u,v);};
   for(int y=0;y<124;y++){
    var col=y<77?Blend(C(0x219bee),C(0xbbf9f4),y/77.0):Blend(C(0x138ecd),C(0x44ead6),(y-77)/47.0);
    box(0,y,336,1,col.ToArgb());
   }
   Action<int,int,int> cloud=(cx,cy,r)=>{
    for(int i=0;i<25;i++){
     int x=cx+rand.Next(-r,r),k=rand.Next(3,r/2+3),h=rand.Next(0,6);
     for(int j=0;j<k;j++){
      int w=(int)Math.Sqrt(k*k-j*j);
      box(x-w,cy-j-h,w*2,1,j<k/3?0xc8edff:0xfffef0);
     }
    }
    box(cx-r-10,cy,2*r+17,2,0xb9e8ff);
   };
   cloud(154,53,29);cloud(312,44,37);cloud(92,38,21);cloud(197,27,14);cloud(240,61,14);
   for(int x=0;x<336;x++){
    int y=65+(int)(6*Math.Sin(x/15.0)+4*Math.Cos(x/9.0))+rand.Next(2);
    box(x,y,1,78-y,0x6ec4c8);
    y=71+(int)(4*Math.Sin(x/18.0))+rand.Next(3);
    box(x,y,1,78-y,0x389fb3);
   }
   for(int i=0;i<410;i++)box(rand.Next(336),rand.Next(78,123),rand.Next(1,10),1,i%5==0?0xd2ffef:0x5fe9ec);
   for(int x=173;x<340;x++){
    double m=Math.Max(0,1-Math.Abs(x-267)/88.0);
    int y=93-(int)(m*42)+rand.Next(3)+(int)(3*Math.Sin(x/10.0));
    int baseY=91+(int)(m*8)+rand.Next(2);
    box(x,baseY,1,2,0xfffee7);
    box(x,y,1,baseY-y,x%8<4?0x327581:0x286077);
    box(x,y,1,rand.Next(5,13),0x08876a);
    box(x,y,1,rand.Next(2,6),0x67cf53);
    box(x,y,1,2,0xc1ef64);
   }
   // Lamp, balcony, roof, shaded masonry and striped tower.
   int tx=262;
   for(int j=0;j<34;j++){
    int w=6+j/10;
    box(tx-w,26+j,w*2+1,1,0x285673);
    box(tx-w+1,26+j,w*2-2,1,j>=11&&j<19?0xe55347:0xfff6cf);
    box(tx+2,26+j,w-2,1,j>=11&&j<19?0xa43e47:0x90c7cd);
   }
   box(253,24,19,3,0x244467);box(255,16,15,8,0x264366);box(257,17,11,6,0xffbd42);
   box(258,17,5,5,0xffffd5);box(264,17,1,7,0x305b72);
   for(int j=0;j<6;j++)box(253+j,15-j,19-3*j,1,j<2?0x972f41:0xff5848);
   box(261,6,1,5,0x304963);box(262,6,7,3,0xff5445);
   for(int j=0;j<3;j++)box(258,30+j*11,3,5,0x284b68);
   box(269,48,19,13,0xffecbd);box(275,53,4,8,0x355269);
   for(int j=0;j<6;j++)box(266+j,48-j,25-2*j,1,j<2?0xb34138:0xff7050);
   for(int i=0;i<32;i++){
    int x=rand.Next(208,327),y=60+Math.Abs(x-267)/3+rand.Next(5);
    box(x,y,6,6,0x0d8363);box(x+1,y-2,4,3,0x7ed846);
   }
   for(int i=0;i<6;i++){
    int x=rand.Next(170,241),y=rand.Next(12,49);
    line(x-4,y-2,x,y,0xffffff);line(x,y,x+3,y-3,0xffffff);
   }
   for(int x=0;x<336;x++){
    int y=117+(int)(6*Math.Sin(x/26.0))-Math.Max(0,x-270)/3+rand.Next(4);
    box(x,y,1,32,0x006451);box(x,y,1,rand.Next(3,9),0x1fa154);box(x,y,1,2,0xbddf40);
    if(x%7==0){box(x,y-3,1,4,0x53b94f);box(x-1,y-4,3,2,x%3==0?0xff7a59:0xfff8ba);}
   }
  }
  for(int x=0;x<201;x++){
   double a=Math.Min(1,(201-x)/118.0);
   for(int y=0;y<124;y++)b.SetPixel(x,y,Blend(b.GetPixel(x,y),C(0x004a59),a*(0.67+y*0.002)));
  }
  return b;
 }
}
