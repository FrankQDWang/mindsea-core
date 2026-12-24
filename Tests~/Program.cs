using System;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "duel") { DuelCommand.Run(args[1], args[2]); return 0; }
        try
        {
            Sensors.Check();
            BodyTests.Check();
            Regression01c.Check();
            ArenaTests.Check();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
        return 0;
    }
}
