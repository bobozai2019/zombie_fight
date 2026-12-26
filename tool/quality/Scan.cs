using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = Path.GetFullPath(args[0]);
var paths = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Order().ToList();
var trees = paths.Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p),
    new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: ["UNITY_EDITOR", "UNITY_STANDALONE_WIN"]),
    Path.GetRelativePath(root, p).Replace('\\','/'))).ToArray();
var compilation = CSharpCompilation.Create("Review", trees,
    new[] { typeof(object).Assembly, typeof(Enumerable).Assembly }.Select(a => MetadataReference.CreateFromFile(a.Location)));
var findings = new List<object>();
var sizes = new Dictionary<string,int>();
var writes = new SortedSet<string>();
var owners = JsonSerializer.Deserialize<Dictionary<string,string[]>>(File.ReadAllText(args[1]))!;
foreach (var tree in trees)
{
    string file = tree.FilePath;
    var model = compilation.GetSemanticModel(tree);
    bool test = file.Contains("/Tests/"), view = file.StartsWith("View/") && !test;
    bool domain = file.StartsWith("Model/") || file.StartsWith("Controller/Application/");
    bool runtime = !test && !file.Contains("/Editor/");
    void Report(string id, SyntaxNode n, string? note = null)
    {
        var member = n.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault();
        var symbol = member == null ? "" : model.GetDeclaredSymbol(member)?.ToDisplayString();
        findings.Add(new { id, file, symbol, line = n.GetLocation().GetLineSpan().StartLinePosition.Line+1,
            detail = note ?? string.Concat(n.DescendantTokens().Select(t => t.Text)) });
    }
    foreach (var n in tree.GetRoot().DescendantNodes())
    {
        var method = n.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        string name = method?.Identifier.Text ?? "";
        bool hot = name is "Update" or "LateUpdate" or "FixedUpdate";
        bool query = name is "Read" or "Preview" or "Estimate" or "DosesFor" or "Targets" or "Check" or "CheckPoint";
        if (n is TypeDeclarationSyntax t)
        {
            string key = model.GetDeclaredSymbol(t)!.ToDisplayString();
            sizes[key] = sizes.GetValueOrDefault(key) + Lines(t);
        }
        if (n is MethodDeclarationSyntax m)
        {
            var controls = m.DescendantNodes().Where(IsControl).ToList();
            int depth = controls.Select(c => 1+c.Ancestors().Count(IsControl)).DefaultIfEmpty().Max();
            int complexity = 1 + controls.Count + m.DescendantNodes().Count(c =>
                c is SwitchExpressionArmSyntax or CaseSwitchLabelSyntax or ConditionalExpressionSyntax ||
                c.IsKind(SyntaxKind.LogicalAndExpression) || c.IsKind(SyntaxKind.LogicalOrExpression));
            int lines = Lines(m), parameters = m.ParameterList.Parameters.Count;
            if (depth>3 || lines>40 || parameters>5 || complexity>10)
                Report("SIZE001",m,$"lines={lines} depth={depth} parameters={parameters} complexity={complexity}");
            if (hot && m.Body?.Statements.Count==0) Report("UNT0001",m);
            if (m.Modifiers.Any(SyntaxKind.AsyncKeyword) && m.ReturnType.ToString()=="void") Report("CS003",m,name);
        }
        if (n is CatchClauseSyntax { Block.Statements.Count: 0 } ||
            n is ThrowStatementSyntax { Expression: IdentifierNameSyntax } && n.Ancestors().Any(x => x is CatchClauseSyntax))
            Report("CS002",n);
        if (n is UsingDirectiveSyntax u)
        {
            string space = u.Name?.ToString() ?? "";
            if (domain && space.StartsWith("UnityEngine")) Report("ARCH002",n);
            if (view && (space.StartsWith("Expedition.Hospital") || space.StartsWith("Expedition.Controllers"))) Report("ARCH001",n);
        }
        if (n is IdentifierNameSyntax identifier && view &&
            model.GetSymbolInfo(identifier).Symbol is INamedTypeSymbol type &&
            type.DeclaringSyntaxReferences.Any(r => r.SyntaxTree.FilePath.StartsWith("Controller/") ||
                r.SyntaxTree.FilePath.StartsWith("Model/Domain/") || r.SyntaxTree.FilePath.StartsWith("Model/Config/")))
            Report("ARCH001",n,type.ToDisplayString());
        if (test && n is AttributeSyntax a && a.Name.ToString() is "Ignore" or "Explicit") Report("TEST001",n);
        if (!runtime) continue;
        if (n is InvocationExpressionSyntax call)
        {
            var target = model.GetSymbolInfo(call).Symbol as IMethodSymbol;
            string api = target?.Name ?? call.Expression.ToString().Split('.').Last().Split('<')[0];
            if (hot && api is "Find" or "FindObjectOfType" or "FindObjectsOfType" or "FindAnyObjectByType" or "FindFirstObjectByType" or "FindObjectsByType"
                && target?.ContainingType.Name != "List") Report("UNITY001",n);
            if (hot && api is "GetComponent" or "Where" or "Select" or "ToArray" or "ToList") Report("UNITY002",n);
            if (api == "Find" && call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax) Report("UNITY005",n);
            if ((view || domain) && (api is "WriteAllText" or "WriteAllBytes" or "ReplaceFile" or "OpenWrite" ||
                (view || file.StartsWith("Model/")) && (api == "Save" || api == "Commit" && call.ArgumentList.Arguments.Count == 0))) Report("SAVE001",n);
            if (domain && query && api is "Save" or "Commit" or "Next" or "roll" or "Act") Report("ARCH004",n);
            if (domain && api is "GetButton" or "GetKey" or "ScreenToWorldPoint") Report("GAME003",n);
            if (domain && api is "Range" or "InitState" && call.Expression.ToString().Contains("Random")) Report("GAME001",n);
            if (runtime && call.Ancestors().Any(x=>x is ConstructorDeclarationSyntax) &&
                n.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.BaseList?.ToString().Contains("MonoBehaviour")==true)
                && (api is "Find" or "GetComponent" or "Instantiate" or "Destroy" || call.ToString().Contains("UnityEngine.")))
                Report("UNITY003",n);
        }
        if (domain && n is ObjectCreationExpressionSyntax creation && creation.Type.ToString().EndsWith("Random") &&
            !(file.EndsWith("HospitalCombat.cs") && name=="Roll") &&
            !(file.EndsWith("HospitalTurns.cs") && name is "Samples" or "Inflict" && creation.ToString().Contains("Battle.seed"))) Report("GAME001",n);
        if (domain && n is BinaryExpressionSyntax or IsPatternExpressionSyntax &&
            n.DescendantNodes().OfType<IdentifierNameSyntax>().Any(x=>x.Identifier.Text is "name" or "move" or "title") &&
            n.DescendantTokens().Any(x=>x.IsKind(SyntaxKind.StringLiteralToken) && x.ValueText.Length>0) &&
            (n.IsKind(SyntaxKind.EqualsExpression) || n.IsKind(SyntaxKind.NotEqualsExpression) || n is IsPatternExpressionSyntax))
            Report("GAME002",n);
        ExpressionSyntax? lhs = n switch
        {
            AssignmentExpressionSyntax assign => assign.Left,
            PostfixUnaryExpressionSyntax post => post.Operand,
            PrefixUnaryExpressionSyntax pre when pre.OperatorToken.Text is "++" or "--" => pre.Operand,
            _ => null
        };
        if (lhs == null) continue;
        if (query && (lhs.ToString().StartsWith("sim.") || lhs.ToString().StartsWith("fight.") &&
            method!.ToString().Contains("var fight=sim.Battle"))) continue;
        if (lhs is ElementAccessExpressionSyntax element) lhs = element.Expression;
        var field = model.GetSymbolInfo(lhs).Symbol as IFieldSymbol;
        if (field?.ContainingNamespace.ToString()!="Expedition.Hospital") continue;
        string keyName = field.ContainingType.Name+"."+field.Name;
        if (!owners.TryGetValue(keyName,out var allowed)) continue;
        writes.Add($"{keyName} {file} {name}");
        if (!allowed.Contains(Path.GetFileNameWithoutExtension(file))) Report("ARCH003",n);
        if (view || file.StartsWith("Controller/Application/")) Report("ARCH005",n);
        if (query && n.Parent is not InitializerExpressionSyntax) Report("ARCH004",n);
    }
    // Evaluate the player branch independently, excluding editor-only imports.
    if (runtime)
    {
        var player = CSharpSyntaxTree.ParseText(tree.GetText(),new CSharpParseOptions(preprocessorSymbols:["UNITY_STANDALONE_WIN"]));
        foreach(var token in player.GetRoot().DescendantTokens().Where(t=>t.ValueText=="UnityEditor"))
            findings.Add(new { id="UNITY003",file,symbol="Player",line=token.GetLocation().GetLineSpan().StartLinePosition.Line+1,detail="UnityEditor" });
    }
}
Console.WriteLine(JsonSerializer.Serialize(new { roslyn=typeof(CSharpCompilation).Assembly.GetName().Version!.ToString(), sizes, writes, findings }));

static bool IsControl(SyntaxNode n) => n is IfStatementSyntax or ForStatementSyntax or WhileStatementSyntax or
    ForEachStatementSyntax or DoStatementSyntax or SwitchStatementSyntax or CatchClauseSyntax;

static int Lines(SyntaxNode n) => n.DescendantTokens().Select(t=>t.GetLocation().GetLineSpan().StartLinePosition.Line).Distinct().Count();
