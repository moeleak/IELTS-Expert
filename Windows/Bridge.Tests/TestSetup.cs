using System.Globalization;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace IELTSExpert.Core.Tests;

[TestClass]
public static class TestSetup
{
    /// <summary>CI repeats the tests with other system languages, because grading must not depend on them.</summary>
    [AssemblyInitialize]
    public static void UseCulture(TestContext _)
    {
        if (Environment.GetEnvironmentVariable("TEST_CULTURE") is not { Length: > 0 } name) return;
        var culture = CultureInfo.GetCultureInfo(name);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = culture;
    }
}
