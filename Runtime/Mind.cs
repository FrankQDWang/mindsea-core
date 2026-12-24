using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using V = System.Numerics.Vector3;

namespace Mindsea {
    // No access to Unity objects, file system or scene queries during Step.
    public struct Sample {
        public bool Valid;
        public V Offset, Relative;
        public float Radius,Age;
    }
    public struct View {
        public V Home, Vel, Pilot, Aim, Foe, Drift;
        public bool Visible, Held, Alt;
        public float Time;
        public Sample Echo;
        public V Stick;     // mindsea/2: the player's movement stick, world space, length <= 1
        public float Qi;    // mindsea/2: own qi left, 0 to 1
    }
    public sealed class Mind {
        enum Op { num,plus,minus,mul,ratio,len,dot,lt,both,either,not,add,sub,scale,unit,cross,select }
        static readonly string[] Sig={
            "s","sss","sss","sss","sss","sv","svv","bss","bbb","bbb","bb",
            "vvv","vvv","vvs","vv","vvv","vbvv"
        };
        static readonly string[] Inputs="home vel pilot aim up zero foe drift visible held alt time r0 r1 incoming offset relative radius age stick qi".Split(' ');
        const int N=21, InputsV1=19;
        struct Node { public Op Op; public int A,B,C; public float Literal; }
        readonly Node[] nodes=new Node[32];
        readonly V[] val=new V[N+32];
        readonly char[] types=new char[N+32];
        int count, save0=-1, save1=-1, push=-1, when=-1;
        public bool SensesIncoming {get; private set;}
        public bool Sees {get; private set;}
        public int Cost { get { return 1+count+(Sees?8:0)+(SensesIncoming?6:0)+(save0>=0?1:0)+(save1>=0?1:0); } }
        public int Count {get{return count;}}
        public bool IsTalisman {get; private set;}
        /// <summary>mindsea/3: whether the condition held in the last Step.</summary>
        public bool Fired {get{return when>=0&&val[when].X!=0;}}
        Mind(){}
        public static Mind Compile(string source){
            if(source==null||source.Length>4096||Encoding.UTF8.GetByteCount(source)>4096)
                throw new FormatException("Max 4096 bytes");
            var m=new Mind();
            var names=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=0;i<InputsV1;i++)m.Declare(names,i);
            int line=0; bool first=true;
            foreach(var raw in source.Split('\n')){
                line++;
                var a=raw.Split('#')[0].Split(new[]{' ','\t','\r'},StringSplitOptions.RemoveEmptyEntries);
                if(a.Length==0)continue;
                var err=new FormatException("Invalid IR at line "+line);
                if(first){
                    if(a.Length!=1||(a[0]!="mindsea/1"&&a[0]!="mindsea/2"&&a[0]!="mindsea/3"))throw err;
                    m.IsTalisman=a[0]=="mindsea/3";
                    if(a[0]!="mindsea/1")for(int i=InputsV1;i<N;i++)m.Declare(names,i);
                    first=false;continue;
                }
                if(a.Length<2||m.push>=0)throw err;
                if(a[0]=="push"||a[0]=="save0"||a[0]=="save1"){
                    if(a.Length!=2)throw err;
                    int id=m.Ref(names,a[1],'v',err);
                    if(a[0]=="push")m.push=id;
                    else if(a[0]=="save0"&&m.save0<0)m.save0=id;
                    else if(a[0]=="save1"&&m.save1<0)m.save1=id;
                    else throw err;
                    continue;
                }
                if(m.IsTalisman&&a[0]=="when"){
                    if(a.Length!=2||m.when>=0)throw err;
                    m.when=m.Ref(names,a[1],'b',err);
                    continue;
                }
                int op=Array.IndexOf(Enum.GetNames(typeof(Op)),a[1]);
                if(op<0 || m.count>=32 || !Regex.IsMatch(a[0],@"\A[a-z][a-z0-9_]{0,23}\z") || names.ContainsKey(a[0]))throw err;
                var node=new Node{Op=(Op)op};
                string sig=Sig[op];
                if(node.Op==Op.num){
                    if(a.Length!=3||!Regex.IsMatch(a[2],@"\A-?[0-9]+(\.[0-9]+)?\z")||
                        !float.TryParse(a[2],NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out node.Literal)
                        || !(Math.Abs(node.Literal)<=1024))throw err;
                }else{
                    if(a.Length!=sig.Length+1)throw err;
                    node.A=m.Ref(names,a[2],sig[1],err);
                    if(sig.Length>2)node.B=m.Ref(names,a[3],sig[2],err);
                    if(sig.Length>3)node.C=m.Ref(names,a[4],sig[3],err);
                }
                names.Add(a[0],N+m.count);
                m.types[N+m.count]=sig[0];
                m.nodes[m.count++]=node;
            }
            if(m.push<0)throw new FormatException("Missing push");
            if(m.IsTalisman&&m.when<0)throw new FormatException("Missing when");
            return m;
        }
        void Declare(Dictionary<string,int> names,int i){names.Add(Inputs[i],i);types[i]="vvvvvvvvbbbsvvbvvssvs"[i];}
        int Ref(Dictionary<string,int> names,string key,char expected,FormatException err){
            int id;
            if(!names.TryGetValue(key,out id)||types[id]!=expected)throw err;
            if(id>=14 && id<19)SensesIncoming=true;
            if(id>=6&&id<=8)Sees=true;
            return id;
        }
        static V Scalar(float s){return new V(s,0,0);}
        static V Bool(bool s){return Scalar(s?1:0);}
        public void Reset(){val[12]=val[13]=V.Zero;}
        // Fresh mind instance for each binding. Caller supplies finite inputs from the simulation.
        public V Step(View v){
            val[0]=v.Home; val[1]=v.Vel; val[2]=v.Pilot; val[3]=v.Aim;
            val[4]=V.UnitY; val[5]=V.Zero; val[6]=v.Visible?v.Foe:V.Zero;
            val[7]=v.Visible?v.Drift:V.Zero; val[8]=Bool(v.Visible);
            val[9]=Bool(v.Held); val[10]=Bool(v.Alt); val[11]=Scalar(v.Time);
            Sample e=v.Echo.Valid?v.Echo:default(Sample);
            val[14]=Bool(e.Valid);val[15]=e.Offset;val[16]=e.Relative;
            val[17]=Scalar(e.Radius);val[18]=Scalar(e.Age);
            val[19]=v.Stick;val[20]=Scalar(v.Qi);
            for(int i=0;i<count;i++){
                var n=nodes[i]; V a=val[n.A],b=val[n.B],c=val[n.C],r;
                switch(n.Op){
                case Op.num:r=Scalar(n.Literal);break;
                case Op.plus:r=Scalar(a.X+b.X);break;
                case Op.minus:r=Scalar(a.X-b.X);break;
                case Op.mul:r=Scalar(a.X*b.X);break;
                case Op.ratio:r=Scalar(Math.Abs(b.X)<0.0001f?0:a.X/b.X);break;
                case Op.len:r=Scalar(a.Length());break;
                case Op.dot:r=Scalar(V.Dot(a,b));break;
                case Op.lt:r=Bool(a.X<b.X);break;
                case Op.both:r=Bool(a.X!=0&&b.X!=0);break;
                case Op.either:r=Bool(a.X!=0||b.X!=0);break;
                case Op.not:r=Bool(a.X==0);break;
                case Op.add:r=a+b;break;
                case Op.sub:r=a-b;break;
                case Op.scale:r=a*b.X;break;
                case Op.unit:r=a.LengthSquared()<1e-8f?V.Zero:V.Normalize(a);break;
                case Op.cross:r=V.Cross(a,b);break;
                case Op.select:r=a.X!=0?b:c;break;
                default:throw new InvalidOperationException();
                }
                val[N+i]=V.Clamp(r,new V(-4096),new V(4096));
            }
            V result=val[push],x=save0<0?val[12]:val[save0],y=save1<0?val[13]:val[save1];
            val[12]=x;val[13]=y;
            return result;
        }
    }
}
