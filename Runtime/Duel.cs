using System;
using System.Globalization;
using V=System.Numerics.Vector3;
namespace Mindsea {
    // The 0.1c match format: scripted keys, fixed aim and five-second rounds.
    public class Entry {
        public readonly string Blade,Stone,Body;
        public readonly int Band;
        public readonly bool Sensor;
        readonly InputFrame[] frames=new InputFrame[300];
        public Entry(string blade,string stone,string csv,string body=null){
            Blade=blade;Stone=stone;Body=string.IsNullOrWhiteSpace(body)?null:body;
            var a=Mind.Compile(blade);var b=Mind.Compile(stone);
            Band=a.Cost+b.Cost;Sensor=a.SensesIncoming||b.SensesIncoming;
            if(Body!=null){var m=Mind.Compile(Body);Band+=m.Cost;Sensor|=m.SensesIncoming;}
            if(Band>72)throw new FormatException("Band "+Band);
            int prev=-1,n=0;
            foreach(string l in csv.Trim().Split('\n')){
                var a6=l.Trim().Split(',');
                if(a6.Length!=6||++n>16)throw new FormatException("timeline");
                int t=int.Parse(a6[0]);
                if(t<0||t>=300||t<=prev||(prev==-1&&t!=0))throw new FormatException("time");
                prev=t;
                var f=new InputFrame{Move=new V(Num(a6[1]),Num(a6[2]),Num(a6[3])),Held=Key(a6[4]),Alt=Key(a6[5])};
                for(;t<300;t++)frames[t]=f;
            }
        }
        static bool Key(string s){if(s=="1")return true;if(s=="0")return false;throw new FormatException("key");}
        static float Num(string s){float x=float.Parse(s,CultureInfo.InvariantCulture);if(!(Math.Abs(x)<=1))throw new FormatException("move");return x;}
        public InputFrame Frame(int seat,int t){
            var f=frames[t];f.Aim=seat==0?V.UnitZ:Exact.Negate(V.UnitZ);
            if(seat==1)f.Move=new V(-f.Move.X,f.Move.Y,-f.Move.Z);
            return f;
        }
    }
    public sealed class Duel {
        public readonly Arena World;
        readonly Entry left,right;
        public Duel(Entry a,Entry b,int seat,float distance,int profile=0){
            left=seat==0?a:b;right=seat==0?b:a;
            var w=World=new Arena(left.Blade,right.Blade,left.Stone,right.Stone,left.Body,right.Body);
            float x=0,y=0,k=0,s=-3;
            if(profile==1){x=.65f;y=.8f;k=.25f;s=-2.5f;}
            if(profile==2){x=-1;y=-.6f;k=-.4f;s=-3.5f;}
            if(profile==3){y=-1.1f;k=.1f;s=2.75f;}
            for(int i=0;i<2;i++){
                float sign=i==0?1:-1;
                V p=w.B[i].P=V.UnitZ*5-new V(x,y,distance)*(float)(.5f*sign);
                w.B[i+2].P=p+new V(k,0,1)*sign;w.B[i+4].P=p+(float)(s*sign)*V.UnitX;
            }
        }
        public bool Finished{get{return World.Finished;}}
        public void Step(){if(!Finished)World.Step(left.Frame(0,World.Tick),right.Frame(1,World.Tick));}
    }
}
