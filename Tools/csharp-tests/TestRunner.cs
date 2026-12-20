using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

public static class TestRunner
{
    public static int Main(string[] args)
    {
        var filter = args.FirstOrDefault() ?? string.Empty;
        var passed = 0;
        var failed = new List<string>();
        var ignored = 0;

        foreach (var fixture in typeof(TestRunner).Assembly.GetTypes().Where(IsFixture).OrderBy(type => type.FullName))
        {
            var setUp = fixture.GetMethods().FirstOrDefault(method => method.IsDefined(typeof(SetUpAttribute)));
            var tearDown = fixture.GetMethods().FirstOrDefault(method => method.IsDefined(typeof(TearDownAttribute)));

            foreach (var test in fixture.GetMethods().Where(IsTest))
            {
                foreach (var arguments in ArgumentSetsOf(test))
                {
                    var name = $"{fixture.Name}.{test.Name}({string.Join(", ", arguments.Select(argument => argument ?? "null"))})";
                    if (!name.Contains(filter)) continue;

                    var instance = Activator.CreateInstance(fixture);
                    try
                    {
                        setUp?.Invoke(instance, null);
                        test.Invoke(instance, arguments);
                        passed++;
                        Console.WriteLine($"PASS {name}");
                    }
                    catch (TargetInvocationException e) when (e.InnerException is IgnoreException)
                    {
                        ignored++;
                        Console.WriteLine($"SKIP {name}: {e.InnerException.Message}");
                    }
                    catch (TargetInvocationException e)
                    {
                        failed.Add(name);
                        Console.WriteLine($"FAIL {name}{Environment.NewLine}{e.InnerException}");
                    }
                    finally
                    {
                        tearDown?.Invoke(instance, null);
                    }
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"{passed} passed, {failed.Count} failed, {ignored} skipped");
        foreach (var name in failed) Console.WriteLine($"  failed: {name}");
        return failed.Count == 0 ? 0 : 1;
    }

    private static bool IsFixture(Type type) => type.IsClass && !type.IsAbstract && type.GetMethods().Any(IsTest);

    private static bool IsTest(MethodInfo method) =>
        method.IsDefined(typeof(TestAttribute)) || method.IsDefined(typeof(TestCaseAttribute));

    private static IEnumerable<object[]> ArgumentSetsOf(MethodInfo test)
    {
        if (test.IsDefined(typeof(TestAttribute))) yield return Array.Empty<object>();
        foreach (var testCase in test.GetCustomAttributes<TestCaseAttribute>()) yield return testCase.Arguments;
    }
}
