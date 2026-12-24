using System;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length > 0) return Trials.Run(args);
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
