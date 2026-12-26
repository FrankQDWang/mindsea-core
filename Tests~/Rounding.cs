using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Unity's Mono keeps the middle of a float sum in double precision, .NET does not, and a fight that differs in one bit
// soon differs in who wins. Both round when a value is cast, stored in a field, passed to a method or returned. So in
// Runtime every single float operation has to end in one of those. This reads the source and lists the ones that do not.
// What it cannot see is found by running the same fights in Unity: Tools~/same.sh.
static class Rounding
{
    static readonly HashSet<string> Vector = new HashSet<string> { "Zero", "UnitX", "UnitY", "UnitZ", "Clamp", "X", "Y", "Z", "Equals", "ToString", ".ctor" };
    static readonly HashSet<string> Maths = new HashSet<string> { "Sqrt", "Abs", "Min", "Max", "Floor", "Ceiling", "Round", "Sign", "PI" };

    public static List<string> Problems(string runtime)
    {
        return Problems(Directory.GetFiles(runtime, "*.cs").OrderBy(f => f, StringComparer.Ordinal).Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));
    }

    public static List<string> Problems(IEnumerable<KeyValuePair<string, string>> files)
    {
        var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Value, new CSharpParseOptions(LanguageVersion.CSharp9), f.Key)).ToList();
        var system = Path.GetDirectoryName(typeof(object).Assembly.Location);
        var references = Directory.GetFiles(system, "System*.dll").Concat(new[] { Path.Combine(system, "mscorlib.dll"), Path.Combine(system, "netstandard.dll") })
            .Where(f => { try { System.Reflection.AssemblyName.GetAssemblyName(f); return true; } catch (BadImageFormatException) { return false; } })
            .Select(f => (MetadataReference)MetadataReference.CreateFromFile(f));
        var program = CSharpCompilation.Create("Runtime", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var problems = program.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
        foreach (var tree in trees)
        {
            var model = program.GetSemanticModel(tree);
            void Say(SyntaxNode n, string what) { problems.Add(tree.FilePath + ":" + (n.GetLocation().GetLineSpan().StartLinePosition.Line + 1) + " " + what + "  " + n); }
            foreach (var n in tree.GetRoot().DescendantNodes())
            {
                if (n is BinaryExpressionSyntax sum && Arithmetic(sum.Kind()) && Float(model, sum) && !model.GetConstantValue(sum).HasValue && !Rounded(model, sum)) Say(sum, "没有取整");
                if (n is AssignmentExpressionSyntax set && Compound(set.Kind()) && Float(model, set.Left) && !Stored(model, set.Left)) Say(set, "局部变量加等没有取整");
                if (n is PrefixUnaryExpressionSyntax minus && n.IsKind(SyntaxKind.UnaryMinusExpression) && model.GetTypeInfo(n).Type?.ToString() == "System.Numerics.Vector3") Say(n, "向量取负，零的正负号各处不一样，用 Exact.Negate");
                if (n is PostfixUnaryExpressionSyntax post && Float(model, post)) Say(post, "没有取整");
                if (n is not SimpleNameSyntax) continue;
                var used = model.GetSymbolInfo(n).Symbol;
                string home = used?.ContainingType?.ToString();
                if (home == "System.Numerics.Vector3" && !Vector.Contains(used.Name)) Say(n, "Vector3 自带的算法各处不一样，用 Exact 里的");
                if ((home == "System.Math" || home == "System.MathF") && !Maths.Contains(used.Name)) Say(n, "各个系统算得不一样");
            }
        }
        return problems;
    }

    static bool Arithmetic(SyntaxKind k) { return k == SyntaxKind.AddExpression || k == SyntaxKind.SubtractExpression || k == SyntaxKind.MultiplyExpression || k == SyntaxKind.DivideExpression || k == SyntaxKind.ModuloExpression; }
    static bool Compound(SyntaxKind k) { return k == SyntaxKind.AddAssignmentExpression || k == SyntaxKind.SubtractAssignmentExpression || k == SyntaxKind.MultiplyAssignmentExpression || k == SyntaxKind.DivideAssignmentExpression; }
    static bool Float(SemanticModel model, ExpressionSyntax e) { return model.GetTypeInfo(e).Type?.SpecialType == SpecialType.System_Single; }

    // Fields and array elements hold 32 bits. Locals and parameters may live in a wider register.
    static bool Stored(SemanticModel model, ExpressionSyntax e)
    {
        return e is ElementAccessExpressionSyntax || model.GetSymbolInfo(e).Symbol is IFieldSymbol;
    }

    static bool Rounded(SemanticModel model, SyntaxNode n)
    {
        SyntaxNode up = n.Parent;
        while (up is ParenthesizedExpressionSyntax) { n = up; up = up.Parent; }
        if (up is CastExpressionSyntax cast) return cast.Type.ToString() == "float";
        if (up is ArgumentSyntax || up is ReturnStatementSyntax || up is ArrowExpressionClauseSyntax) return true;
        if (up is AssignmentExpressionSyntax set) return set.Right == n && set.IsKind(SyntaxKind.SimpleAssignmentExpression) && Stored(model, set.Left) && (set.Parent is ExpressionStatementSyntax || set.Parent is InitializerExpressionSyntax);
        return false;
    }
}
