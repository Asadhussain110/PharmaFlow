using PharmaFlow.Tests;

// Minimal self-contained test runner: no external test-framework dependency.
// Exits with code 1 when any test fails.

var tests = new GS1ParserTests();
var methods = typeof(GS1ParserTests).GetMethods()
    .Where(m => m.Name.StartsWith("Test_", StringComparison.Ordinal))
    .OrderBy(m => m.Name)
    .ToList();

int passed = 0, failed = 0;
foreach (var method in methods)
{
    try
    {
        method.Invoke(tests, null);
        Console.WriteLine($"PASS: {method.Name}");
        passed++;
    }
    catch (Exception ex)
    {
        var actual = ex.InnerException ?? ex;
        Console.WriteLine($"FAIL: {method.Name}: {actual.Message}");
        failed++;
    }
}

Console.WriteLine($"{passed} passed, {failed} failed, {passed + failed} total.");
return failed == 0 ? 0 : 1;
