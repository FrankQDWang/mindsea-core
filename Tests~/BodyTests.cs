using Mindsea;
using System;
using V=System.Numerics.Vector3;
class BodyTests {
    const string nil="mindsea/1\npush zero";
    static void Test(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("ok "+s);}
    public static void Check(){
        var f=new InputFrame{Move=V.UnitX,Aim=V.UnitZ,Held=true};
        var g=new InputFrame{Aim=-V.UnitZ};
        var w=new Arena(nil,nil,nil,nil,"mindsea/1\na num 10\nv scale up a\npush v");
        w.Step(f,f);
        Test(w.MoveCommand[0]==V.UnitY && w.MoveCommand[1]==V.UnitX,"body replaces stick and clamps, other pilot fallback");
        Test(Math.Abs(w.B[0].Velocity.Y-.3f)<.00001f && w.Qi[0]==900,"unchanged acceleration and no qi bill");
        for(int n=1;n<40;n++)w.Step(f,f);
        Test(Math.Abs(w.B[0].Velocity.Length()-8)<.00001f,"speed limit");
        w=new Arena(nil,nil,nil,nil,"mindsea/1\nv select held up aim\npush v");
        w.Step(f,g);w.Step(g,g);Test(w.MoveCommand[0]==V.UnitY,"held for two ticks");
        w.Step(g,g);Test(w.MoveCommand[0]==-V.UnitZ,"next command reads buttons");
        w=new Arena(nil,nil,nil,nil,"mindsea/1\nsave0 up\npush r0","mindsea/1\npush r0");
        w.Qi[0]=0;
        w.Step(f,g);w.Step(f,g);w.Step(f,g);
        Test(w.MoveCommand[0]==V.UnitY && w.MoveCommand[1]==V.Zero,"independent body memory at zero qi");
        w=new Arena(nil,nil,nil,nil,"mindsea/1\npush foe","mindsea/1\npush home");
        w.Step(f,g);Test(w.MoveCommand[0]==V.UnitZ&&w.MoveCommand[1]==V.Zero,"pilot frame");
        w.B[1].P=22*V.UnitZ;w.Step(f,g);w.Step(f,g);
        Test(w.MoveCommand[0]==V.Zero,"visibility");
        w=new Arena(nil,nil,nil,nil,"mindsea/1\npush offset"); w.Qi[0]=0;
        w.B[3].P=V.UnitZ*4;w.B[3].Velocity=-V.UnitZ;
        w.Step(f,g);Test(w.MoveCommand[0]==V.UnitZ&&w.BodyReads[0]==1,"body sensor at zero qi");
        w=new Arena("mindsea/1\npush offset",nil,nil,nil,"mindsea/1\npush offset");
        w.BodySensorOff[0]=true;w.B[3].P=V.UnitZ*4;w.B[3].Velocity=-V.UnitZ;
        w.Step(f,g);Test(w.MoveCommand[0]==V.Zero&&w.B[2].Velocity.Z>0&&w.BodyReads[0]==0&&w.ReadSteps[0]==1,"selective sensor control");
        string many="mindsea/1\n";for(int i=0;i<32;i++)many+="x"+i+" add zero zero\n";many+="push zero";
        bool rejected=false;try{new Arena(many,nil,many,nil,"mindsea/1\npush incoming");}catch(FormatException){rejected=true;}
        Test(rejected,"body output type");
        rejected=false;try{new Entry(many,many,"0,0,0,0,0,0","mindsea/1\npush offset");}catch(FormatException){rejected=true;}
        Test(rejected,"shared 72 bandwidth");
        var e=new Entry(nil,nil,"0,0,0,0,0,0","mindsea/1\npush aim");var duel=new Duel(e,e,1,10);
        duel.Step();Test(duel.World.MoveCommand[1]==-V.UnitZ&&duel.World.MoveCommand[0]==V.UnitZ,"swapped entry binding");
    }
}
