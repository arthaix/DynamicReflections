// Original vector artwork. Built offline and embedded as a single texture.
// No system typeface or game asset is copied into the package.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Collections.Generic;

class Artwork {
    static Graphics g;
    static Pen pen;
    static Color white=Color.White;
    static Color mint=Color.FromArgb(106,234,201);
    static Color ice=Color.FromArgb(128,165,252);
    static void Stroke(Color c,float w){
        if(pen!=null)pen.Dispose();
        pen=new Pen(c,w){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
    }
    static void L(params float[] points){
        PointF[] v=new PointF[points.Length/2];
        for(int i=0;i<v.Length;i++)v[i]=new PointF(points[2*i],points[2*i+1]);
        g.DrawLines(pen,v);
    }
    static void C(float x,float y,float r){g.DrawEllipse(pen,x-r,y-r,r*2,r*2);}
    static void P(Color c,params int[] pts){
        Point[] v=new Point[pts.Length/2];
        for(int i=0;i<v.Length;i++)v[i]=new Point(pts[2*i],pts[2*i+1]);
        using(var b=new SolidBrush(c))g.FillPolygon(b,v);
    }
    static void Icon(int id){
        Stroke(white,2.1f);
        switch(id){
            case 0:
                P(ice,2,27,15,4,19,11,10,27);
                P(mint,15,4,21,4,31,27,24,27);
                P(white,10,27,15,19,22,19,17,27);
                break;
            case 1:
                L(4,8,18,4,18,25,4,28,4,8);
                L(18,4,28,9,28,28,18,25);L(4,17,18,14,28,18);L(11,6,11,26);
                break;
            case 2:
                L(4,23,4,16,7,13,10,7,22,7,25,13,28,16,28,23,4,23);
                L(7,13,25,13);L(4,12,6,13);L(26,13,28,12);L(7,24,7,26);L(25,24,25,26);
                L(8,18,11,19);L(21,19,24,18);break;
            case 3:
                C(16,16,12);
                for(int i=0;i<6;i++){
                    var st=g.Save();g.TranslateTransform(16,16);g.RotateTransform(i*60);L(-7,-9.6f,1,-9.6f+14);g.Restore(st);
                }break;
            case 4:
                C(16,10,5);L(4,10,6,10);L(26,10,28,10);
                for(int i=0;i<2;i++){
                    int y=19+i*6;
                    g.DrawBeziers(pen,new[]{new Point(3,y),new Point(8,y),new Point(8,y-5),new Point(16,y-1),
                                new Point(24,y+3),new Point(24,y-2),new Point(29,y-2)});
                }break;
            case 5:C(16,16,12);g.DrawEllipse(pen,10,4,12,24);L(4,16,28,16);break;
            case 6:g.DrawArc(pen,5,5,22,22,207,306);L(4,4,5,12,12,11);break;
            case 7:L(7,7,25,25);L(25,7,7,25);break;
            case 8:L(4,10,10,10,12,6,20,6,22,10,28,10,28,26,4,26,4,10);C(16,17,5);break;
            case 9:L(11,7,20,16,11,25);break;
            case 10:L(6,16,13,23,26,9);break;
            case 11:L(16,3,16,15);g.DrawArc(pen,5,5,22,22,-58,296);break;
        }
    }

    // Frame, a single-line geometric display face for the logotype and readouts.
    // 20 x 28 grid. Round terminals, open 4 and tabular digits.
    static readonly Dictionary<char,string> Face=new Dictionary<char,string>{
        {'0',"M 3 10 Q 3 4 9 4 L 11 4 Q 17 4 17 10 L 17 18 Q 17 24 11 24 L 9 24 Q 3 24 3 18 Z"},
        {'1',"M 5 8 L 11 4 L 11 24 M 5 24 L 17 24"},
        {'2',"M 3 9 Q 3 4 10 4 Q 17 4 17 9 Q 17 12 13 14 L 6 18 Q 3 20 3 24 L 17 24"},
        {'3',"M 3 7 Q 5 4 10 4 Q 17 4 17 9 Q 17 14 10 14 L 8 14 M 10 14 Q 17 14 17 19 Q 17 24 10 24 Q 5 24 3 21"},
        {'4',"M 11 4 L 2 18 L 18 18 M 14 10 L 14 24"},
        {'5',"M 17 4 L 4 4 L 3 14 Q 5 12 10 12 Q 17 12 17 18 Q 17 24 10 24 Q 5 24 3 21"},
        {'6',"M 16 6 Q 14 4 10 4 Q 3 4 3 12 L 3 18 Q 3 24 10 24 Q 17 24 17 18 Q 17 12 10 12 Q 3 12 3 18"},
        {'7',"M 3 4 L 17 4 L 7 24"},
        {'8',"M 10 14 Q 3 14 3 19 Q 3 24 10 24 Q 17 24 17 19 Q 17 14 10 14 Q 4 14 4 9 Q 4 4 10 4 Q 16 4 16 9 Q 16 14 10 14"},
        {'9',"M 4 22 Q 6 24 10 24 Q 17 24 17 16 L 17 10 Q 17 4 10 4 Q 3 4 3 10 Q 3 16 10 16 Q 17 16 17 10"},
        {'.',"M 10 23 L 10 23.5"},{',',"M 10 22 L 9 26"},{'-',"M 5 14 L 15 14"},{'+',"M 3 14 L 17 14 M 10 7 L 10 21"},
        {'%',"M 3 24 L 17 4"},{'°',"M 7 8 Q 7 4 11 4 Q 15 4 15 8 Q 15 12 11 12 Q 7 12 7 8"},
        {'G',"M 17 8 Q 16 4 10 4 Q 2 4 2 11 L 2 17 Q 2 24 10 24 Q 18 24 18 18 L 18 15 L 11 15"},
        {'R',"M 3 24 L 3 4 L 11 4 Q 17 4 17 10 Q 17 15 11 15 L 4 15 M 10 15 L 18 24"},
        {'A',"M 1 24 L 9 4 L 11 4 L 19 24 M 5 17 L 15 17"},
        {'P',"M 3 24 L 3 4 L 11 4 Q 17 4 17 10 Q 17 16 11 16 L 4 16"},
        {'H',"M 3 4 L 3 24 M 17 4 L 17 24 M 3 14 L 17 14"},
        {'I',"M 4 4 L 4 24"},
        {'C',"M 18 9 Q 17 4 10 4 Q 2 4 2 12 L 2 16 Q 2 24 10 24 Q 17 24 18 19"},
        {'S',"M 17 8 Q 16 4 10 4 Q 3 4 3 9 Q 3 13 10 14 Q 17 15 17 19 Q 17 24 10 24 Q 4 24 3 20"},
        {'U',"M 3 4 L 3 17 Q 3 24 10 24 Q 17 24 17 17 L 17 4"},
        {'T',"M 2 4 L 18 4 M 10 4 L 10 24"},
        {'E',"M 17 4 L 3 4 L 3 24 L 17 24 M 3 14 L 15 14"}
    };
    static void Display(){
        foreach(string pair in "О0 КK НH АA СC ТT ЕE РP МM ВB З3".Split(' ')){
            if(pair[1]!='K' && pair[1]!='M' && pair[1]!='B')Face[pair[0]]=Face[pair[1]];
        }
        Face['K']=Face['К']="M 3 4 L 3 24 M 17 4 L 3 17 M 9 12 L 18 24";
        Face['M']=Face['М']="M 2 24 L 2 4 L 10 18 L 18 4 L 18 24";
        Face['B']=Face['В']="M 3 24 L 3 4 L 10 4 Q 17 4 17 9 Q 17 14 10 14 L 3 14 M 10 14 Q 18 14 18 19 Q 18 24 11 24 L 3 24";
        Face['И']="M 3 4 L 3 24 L 17 4 L 17 24";
        Face['Л']="M 1 24 Q 5 24 5 15 L 5 4 L 17 4 L 17 24";
        Face['П']="M 3 24 L 3 4 L 17 4 L 17 24";
        Face['Ф']="M 10 3 L 10 25 M 10 6 Q 1 6 1 14 Q 1 22 10 22 Q 19 22 19 14 Q 19 6 10 6";
        Face['Ь']="M 3 4 L 3 24 L 11 24 Q 17 24 17 18 Q 17 12 11 12 L 3 12";
        Face['Ж']="M 10 4 L 10 24 M 2 4 L 9 14 L 2 24 M 18 4 L 11 14 L 18 24";
        Face['Я']="M 17 24 L 17 4 L 10 4 Q 3 4 3 10 Q 3 16 10 16 L 17 16 M 10 16 L 3 24";
        Face['Д']="M 2 25 L 2 21 L 18 21 L 18 25 M 4 21 Q 6 17 6 4 L 15 4 L 15 21";
        Face['Ы']="M 2 4 L 2 24 L 7 24 Q 13 24 13 18 Q 13 12 7 12 L 2 12 M 18 4 L 18 24";
        Face['O']=Face['0'];Face['D']="M 3 24 L 3 4 L 9 4 Q 18 4 18 14 Q 18 24 9 24 Z";
        Face['F']="M 3 24 L 3 4 L 17 4 M 3 14 L 14 14";
        Face['J']="M 16 4 L 16 18 Q 16 24 9 24 Q 3 24 3 18";
        Face['L']="M 3 4 L 3 24 L 17 24";Face['N']="M 3 24 L 3 4 L 17 24 L 17 4";
        Face['V']="M 1 4 L 9 24 L 11 24 L 19 4";
        Face['W']="M 1 4 L 5 24 L 10 9 L 15 24 L 19 4";
        Face['Y']="M 2 4 L 10 15 L 18 4 M 10 15 L 10 24";
        Face['Z']="M 3 4 L 17 4 L 3 24 L 17 24";
        Stroke(white,2.65f);
        int i=0;
        foreach(char c in "ОКНАИСТЕЛРПМФЬЖЯВДЗЫABCDEFGHIJKLMNOPRSTUVWYZ"){
            g.ResetTransform();g.TranslateTransform(400+i%11*36,640+i/11*50);g.ScaleTransform(1.76f,1.76f);
            Glyph(c);i++;
        }
    }
    static void Glyph(char c){
        string[] cmd=Face[c].Split(' ');int i=0;
        Func<float> val=()=>float.Parse(cmd[i++],CultureInfo.InvariantCulture);
        float x=0,y=0;
        using(var p=new GraphicsPath()){
            while(i<cmd.Length){
                switch(cmd[i++]){
                    case "M":p.StartFigure();x=val();y=val();break;
                    case "L":float u=val(),v=val();p.AddLine(x,y,u,v);x=u;y=v;break;
                    case "Q":
                        float a=val(),b=val(),s=val(),t=val();
                        p.AddBezier(x,y,(x+2*a)/3,(y+2*b)/3,(s+2*a)/3,(t+2*b)/3,s,t);
                        x=s;y=t;break;
                    case "Z":p.CloseFigure();break;
                }
            }
            g.DrawPath(pen,p);
        }
        if(c=='%'){C(5,8,3);C(15,20,3);}
    }

    static void Hero(int id){
        // Perspective curtain wall, streamlined train, a lens, water and a globe.
        Stroke(Color.FromArgb(74,ice),.7f);
        if(id==0){
            for(int i=0;i<3;i++){
                int x=13+54*i, y=54-22*i;
                if(i==2){x-=11;y+=6;}
                P(Color.FromArgb(20,ice),x,y+11,x+43,y,x+71,y+11,x+71,96,x,96);
                Stroke(Color.FromArgb(80,ice),.85f);
                for(int j=0;j<=4;j++)L(x+43+7*j,y+j*2.7f,x+43+7*j,96);
                for(int j=0;j<12;j++){
                    float z=y+j*7.5f;if(z>96)break;
                    L(x+43,z,x+71,Math.Min(96,z+11-j*.8f));
                }
                Stroke(Color.FromArgb(140,mint),.85f);
                for(int j=0;j<=6;j++)L(x+j*7.17f,y+11-j*1.83f,x+j*7.17f,96);
                for(int j=0;j<12;j++){
                    float z=y+j*7.5f;if(z>96)break;
                    L(x+43,z,x,Math.Min(96,z+11-j*.8f));
                }
            }
        }else if(id==1){
            Stroke(Color.FromArgb(173,mint),1.25f);
            g.DrawBezier(pen,190,17,95,20,103,22,62,54);
            g.DrawBezier(pen,62,54,10,75,25,87,68,85);
            L(68,85,195,66);L(32,76,67,78,194,61);
            Stroke(Color.FromArgb(168,ice),1);
            L(45,64,76,64,109,42,188,36);
            P(Color.FromArgb(65,mint),69,52,98,32,115,31,86,52);
            L(65,53,85,53,117,30,98,31);L(112,46,192,39,192,49,94,58,112,46);
            for(int i=0;i<6;i++)L(120+13*i,46-i,113+13*i,56-i*1.5f);
            L(48,70,62,70,71,67);L(75,90,195,71);L(74,96,195,74);
        }else if(id==2){
            for(int i=0;i<3;i++){Stroke(Color.FromArgb(65+i*26,ice),1);C(104+11*i,51,39);}
            Stroke(Color.FromArgb(160,mint),1);C(137,51,39);C(137,51,34);
            for(int i=0;i<8;i++){
                var state=g.Save();g.TranslateTransform(137,51);g.RotateTransform(i*45);
                L(-29,-17,0,-12,9,-8);g.Restore(state);
            }
            Stroke(Color.FromArgb(100,ice),1);L(8,51,84,51);L(26,38,88,51,26,64);
        }else if(id==3){
            Stroke(Color.FromArgb(120,ice),1);g.DrawArc(pen,100,12,52,52,180,180);
            for(int j=0;j<12;j++){
                Stroke(Color.FromArgb(45+10*j,mint),1);
                var pts=new PointF[81];
                for(int i=0;i<=80;i++){
                    double a=i*.098+.23*j;
                    pts[i]=new PointF(10+i*2.3f,57+j*2.3f+(float)(Math.Sin(a)*10+Math.Sin(a*1.6)*6));
                }g.DrawLines(pen,pts);
            }
        }else{
            Stroke(Color.FromArgb(135,mint),1);C(125,50,40);
            for(int i=1;i<=3;i++)g.DrawEllipse(pen,125-i*11,10,i*22,80);
            Stroke(Color.FromArgb(138,ice),1);
            for(int i=-2;i<=2;i++){float y=i*13,x=(float)Math.Sqrt(1600-y*y);L(125-x,50+y,125+x,50+y);}
        }
    }
    static void Main(string[] args){
        using(var b=new Bitmap(800,840,PixelFormat.Format32bppArgb))
        using(g=Graphics.FromImage(b)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            for(int i=0;i<12;i++){
                g.ResetTransform();g.TranslateTransform(i*64,0);g.ScaleTransform(2,2);Icon(i);
            }
            Stroke(white,2.7f);int d=0;
            foreach(char c in "0123456789.,%-°+"){
                g.ResetTransform();g.TranslateTransform(d++*40,72);g.ScaleTransform(2,2);Glyph(c);
            }
            Display(); // Register the full alphabet before drawing the title.
            int x=0;Stroke(white,3.35f);
            foreach(char c in "DYNAMIC REFLECTIONS"){
                if(c==' '){x+=28;Stroke(white,2.3f);continue;}
                g.ResetTransform();g.TranslateTransform(x,147);g.ScaleTransform(2,2);
                Glyph(c);x+=c=='I'?22:44;
            }
            for(int i=0;i<5;i++){
                g.ResetTransform();g.TranslateTransform(i%2*400,240+i/2*200);g.ScaleTransform(2,2);Hero(i);
            }
            pen.Dispose();b.Save(args[0],ImageFormat.Png);
        }
    }
}
