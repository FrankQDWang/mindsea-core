using System;
using Mindsea;
using V=System.Numerics.Vector3;
class Sensors {
    const string nil="mindsea/1\npush zero";
    static void Test(bool b,string s){if(!b)throw new Exception(s);Console.WriteLine("ok "+s);}
    public static void Check(){
        var w=new Arena(nil,nil);
        w.B[2].P=V.UnitY;w.B[2].Velocity=-V.UnitY;
        Test(!w.Scan(0).Valid,"ignore own objects");
        w.B[3].P=V.UnitZ*6;w.B[3].Velocity=-V.UnitZ;
        Test(w.Scan(0).Valid,"inclusive range");
        w.B[3].P=V.UnitZ*6.01f;Test(!w.Scan(0).Valid,"outside range");
        w.B[3].P=V.UnitZ*4;w.B[3].Velocity=V.UnitX;Test(!w.Scan(0).Valid,"tangent");
        w.B[3].Velocity=V.UnitZ;Test(!w.Scan(0).Valid,"receding");
        w.B[0].Velocity=2*V.UnitZ;Test(w.Scan(0).Relative==-V.UnitZ,"pilot relative velocity");
        w.B[5].P=V.UnitX*4;w.B[5].Velocity=-V.UnitX;Test(w.Scan(0).Radius==.12f,"tie");
        w.B[5].P=V.UnitX*3;Test(w.Scan(0).Radius==.3f,"nearest");
        w=new Arena("mindsea/1\na num 20\nb scale up a\nc select incoming b zero\npush c",nil);
        w.B[3].P=V.UnitZ*5;w.B[3].Velocity=-V.UnitZ;
        var f=new InputFrame();
        w.Step(f,f); Test(w.B[2].Velocity.Y>0&&w.Echo[0].Age==0,"sensor drives force");
        w.B[3].Velocity=2*V.UnitZ;
        for(int t=1;t<=5;t++)w.Step(f,f);
        Test(w.Echo[0].Offset.Z==5&&Math.Abs(w.Echo[0].Age-5f/60)<1e-6f,"sample and hold");
        w.Step(f,f);Test(!w.Echo[0].Valid&&w.Echo[0].Relative==V.Zero,"sample cleared");
        var m=Mind.Compile("mindsea/1\na scale offset age\nb scale relative radius\nc select incoming a b\npush c");
        Test(m.Cost==10,"single surcharge");
        Test(m.Step(new View{Echo=new Sample{Relative=V.One,Radius=1}})==V.Zero,"invalid sample masked");
        Test(m.Step(new View{Echo=new Sample{Valid=true,Offset=V.One,Age=.5f}})==V.One*.5f,"age and offset");
        var q=new Arena("mindsea/1\npush relative",nil);q.Mute[0]=true;
        q.B[3].P=V.UnitZ*5;q.B[3].Velocity=-V.UnitZ;q.Step(f,f);
        Test(!q.Echo[0].Valid&&q.B[2].Velocity==V.Zero,"muted control");
    }
}
