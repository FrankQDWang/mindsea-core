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
        public V Vein;      // mindsea/2: from here to the middle of the spirit vein
    }
    public sealed class Mind {
        enum Op { num,plus,minus,mul,ratio,len,dot,lt,both,either,not,add,sub,scale,unit,cross,select }
        static readonly string[] Sig={
            "s","sss","sss","sss","sss","sv","svv","bss","bbb","bbb","bb",
            "vvv","vvv","vvs","vv","vvv","vbvv"
        };
        static readonly string[] Inputs="home vel pilot aim up zero foe drift visible held alt time r0 r1 incoming offset relative radius age stick qi vein".Split(' ');
        const int N=22, InputsV1=19;
        // home vel aim up zero time r0 r1 qi vein
        const int FieldInputs=1<<0|1<<1|1<<3|1<<4|1<<5|1<<11|1<<12|1<<13|1<<20|1<<21;
        struct Node { public Op Op; public int A,B,C; public float Literal; }
        readonly Node[] nodes=new Node[32];
        readonly V[] val=new V[N+32];
        readonly char[] types=new char[N+32];
        int count, save0=-1, save1=-1, push=-1, when=-1;
        public bool SensesIncoming {get; private set;}
        public bool Sees {get; private set;}
        int used;
        /// <summary>The first input this script reads that a field has no answer for, or null.</summary>
        public string NotForFields {get{for(int i=0;i<N;i++)if((used>>i&1)!=0&&(FieldInputs>>i&1)==0)return Inputs[i];return null;}}
        public int Cost { get { return 1+count+(Sees?8:0)+(SensesIncoming?6:0)+(save0>=0?1:0)+(save1>=0?1:0); } }
        public int Count {get{return count;}}
        public bool IsTalisman {get; private set;}
        /// <summary>mindsea/3: whether the condition held in the last Step.</summary>
        public bool Fired {get{return when>=0&&val[when].X!=0;}}
        Mind(){}
        /// <summary>Throws a FormatException that says in Chinese which line is wrong and why.</summary>
        public static Mind Compile(string source){
            if(source==null||source.Length>4096||Encoding.UTF8.GetByteCount(source)>4096)
                throw new FormatException("内容为空或超过 4096 字节");
            var m=new Mind();
            var names=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=0;i<InputsV1;i++)m.Declare(names,i);
            int line=0; bool first=true;
            foreach(var raw in source.Split('\n')){
                line++;
                var a=raw.Split('#')[0].Split(new[]{' ','\t','\r'},StringSplitOptions.RemoveEmptyEntries);
                if(a.Length==0)continue;
                try{
                    if(first){
                        if(a.Length!=1||(a[0]!="mindsea/1"&&a[0]!="mindsea/2"&&a[0]!="mindsea/3"))
                            throw new FormatException("第一行要写语言版本：mindsea/2，符咒和灵盾写 mindsea/3");
                        m.IsTalisman=a[0]=="mindsea/3";
                        if(a[0]!="mindsea/1")for(int i=InputsV1;i<N;i++)m.Declare(names,i);
                        first=false;
                    }else m.Line(names,a);
                }catch(FormatException e){throw new FormatException("第 "+line+" 行："+e.Message);}
            }
            if(m.push<0)throw new FormatException("缺少最后一行 push");
            if(m.IsTalisman&&m.when<0)throw new FormatException("缺少 when。符咒要写明什么时候触发，灵盾要写明什么时候撑着");
            return m;
        }
        void Line(Dictionary<string,int> names,string[] a){
            if(push>=0)throw new FormatException("push 必须是最后一行，它后面不能再写");
            if(a[0]=="when"&&!IsTalisman)throw new FormatException("when 只能用在符咒和灵盾里，它们第一行写 mindsea/3");
            if(a[0]=="push"||a[0]=="save0"||a[0]=="save1"||a[0]=="when"){
                if(a.Length!=2)throw new FormatException(a[0]+" 后面要写一个名字");
                if(a[0]=="save0"&&save0>=0||a[0]=="save1"&&save1>=0||a[0]=="when"&&when>=0)
                    throw new FormatException(a[0]+" 只能写一次");
                int id=Ref(names,a[1],a[0]=="when"?'b':'v',a[0]+" ");
                if(a[0]=="push")push=id;else if(a[0]=="save0")save0=id;else if(a[0]=="save1")save1=id;else when=id;
                return;
            }
            if(a.Length<2)throw new FormatException("看不懂 "+a[0]+"，写法是：名字 运算 参数");
            int op=Array.IndexOf(Enum.GetNames(typeof(Op)),a[1]);
            if(op<0)throw new FormatException("没有叫 "+a[1]+" 的运算，可用的有："+string.Join(" ",Enum.GetNames(typeof(Op))));
            if(count>=32)throw new FormatException("最多写 32 个运算");
            if(!Regex.IsMatch(a[0],@"\A[a-z][a-z0-9_]{0,23}\z"))
                throw new FormatException("名字 "+a[0]+" 不合规，要以小写字母开头，只含小写字母、数字和下划线，最长 24 个字符");
            if(names.ContainsKey(a[0]))throw new FormatException("名字 "+a[0]+" 已经有了，换一个");
            var node=new Node{Op=(Op)op};
            string sig=Sig[op];
            if(node.Op==Op.num){
                if(a.Length!=3||!Regex.IsMatch(a[2],@"\A-?[0-9]+(\.[0-9]+)?\z")||
                    !float.TryParse(a[2],NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out node.Literal)
                    || !(Math.Abs(node.Literal)<=1024))throw new FormatException("num 后面要写一个 -1024 到 1024 之间的数，比如 0.5");
            }else{
                if(a.Length!=sig.Length+1){
                    string usage="";
                    for(int i=1;i<sig.Length;i++)usage+=" "+Kind(sig[i]);
                    throw new FormatException(a[1]+" 要 "+(sig.Length-1)+" 个参数，写了 "+(a.Length-2)+" 个。写法："+a[0]+" "+a[1]+usage);
                }
                node.A=Ref(names,a[2],sig[1],a[1]+" 的第 1 个参数");
                if(sig.Length>2)node.B=Ref(names,a[3],sig[2],a[1]+" 的第 2 个参数");
                if(sig.Length>3)node.C=Ref(names,a[4],sig[3],a[1]+" 的第 3 个参数");
            }
            names.Add(a[0],N+count);
            types[N+count]=sig[0];
            nodes[count++]=node;
        }
        static string Kind(char type){return type=='v'?"向量":type=='s'?"数值":"布尔";}
        void Declare(Dictionary<string,int> names,int i){names.Add(Inputs[i],i);types[i]="vvvvvvvvbbbsvvbvvssvsv"[i];}
        int Ref(Dictionary<string,int> names,string key,char expected,string place){
            int id;
            if(!names.TryGetValue(key,out id))
                throw new FormatException(Array.IndexOf(Inputs,key)>=0?key+" 要在 mindsea/2 或 mindsea/3 里才能用"
                    :"找不到 "+key+"，名字要先在前面定义，数字要先用 num 起个名字");
            if(types[id]!=expected)throw new FormatException(place+"要"+Kind(expected)+"，"+key+" 是"+Kind(types[id]));
            if(id<N)used|=1<<id;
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
            val[19]=v.Stick;val[20]=Scalar(v.Qi);val[21]=v.Vein;
            for(int i=0;i<count;i++){
                var n=nodes[i]; V a=val[n.A],b=val[n.B],c=val[n.C],r;
                switch(n.Op){
                case Op.num:r=Scalar(n.Literal);break;
                case Op.plus:r=Scalar(a.X+b.X);break;
                case Op.minus:r=Scalar(a.X-b.X);break;
                case Op.mul:r=Scalar(a.X*b.X);break;
                case Op.ratio:r=Scalar(Math.Abs(b.X)<0.0001f?0:(float)(a.X/b.X));break;
                case Op.len:r=Scalar(Exact.Length(a));break;
                case Op.dot:r=Scalar(Exact.Dot(a,b));break;
                case Op.lt:r=Bool(a.X<b.X);break;
                case Op.both:r=Bool(a.X!=0&&b.X!=0);break;
                case Op.either:r=Bool(a.X!=0||b.X!=0);break;
                case Op.not:r=Bool(a.X==0);break;
                case Op.add:r=a+b;break;
                case Op.sub:r=a-b;break;
                case Op.scale:r=a*b.X;break;
                case Op.unit:r=Exact.LengthSquared(a)<1e-8f?V.Zero:Exact.Normalize(a);break;
                case Op.cross:r=Exact.Cross(a,b);break;
                case Op.select:r=a.X!=0?b:c;break;
                default:throw new InvalidOperationException();
                }
                val[N+i]=V.Clamp(r,new V(-4096),new V(4096));
            }
            V result=val[push],x=save0<0?val[12]:val[save0],y=save1<0?val[13]:val[save1];
            val[12]=x;val[13]=y;
            return result;
        }
        /// <summary>What Step would answer to this view. The saved registers stay as they are.</summary>
        public V Ask(View v){
            V x=val[12],y=val[13],result=Step(v);
            val[12]=x;val[13]=y;
            return result;
        }
    }
}
