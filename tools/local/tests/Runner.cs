using System.Reflection;
using Xunit;
// Started with the word of the hub for its reader of documents, this program is that reader, as
// the hub is when it starts itself a second time. The tests of the reader start it so.
if (Gatehouse.Hub.DocumentReading.IsAskedFor(args))
{
    Environment.Exit(await Gatehouse.Hub.DocumentReading.AnswerAsync(args, Console.OpenStandardInput(), Console.OpenStandardOutput()));
}

// Runs every Fact and Theory of the test files compiled into this program. Arguments: a word
// runs only the tests whose name holds it, and --list prints every test that passed.
var filter = args.FirstOrDefault(argument => !argument.StartsWith("--", StringComparison.Ordinal));
var list = args.Contains("--list");
int passed = 0, failed = 0;
var perProject = new SortedDictionary<string, (int Passed, int Failed)>(StringComparer.Ordinal);
foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.IsClass && t.IsPublic && !t.IsAbstract).OrderBy(t => t.FullName))
{
    var project = type.Namespace ?? "(no namespace)";
    foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.GetCustomAttribute<FactAttribute>() is not null))
    {
        if (filter is not null && !(type.Name + "." + method.Name).Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
        var rows = method.GetCustomAttributes<InlineDataAttribute>().Select(a => a.Data).ToList();
        if (rows.Count == 0) rows.Add([]);
        foreach (var row in rows)
        {
            var name = type.Name + "." + method.Name + (row.Length > 0 ? "(" + string.Join(", ", row.Select(v => v?.ToString() ?? "null")) + ")" : "");
            var count = perProject.GetValueOrDefault(project);
            try
            {
                var instance = Activator.CreateInstance(type);
                try
                {
                    var result = method.Invoke(instance, row);
                    if (result is Task task) await task;
                }
                finally
                {
                    // xUnit disposes a test class after each test, and so does this runner: a
                    // test that made a folder takes it away there.
                    (instance as IDisposable)?.Dispose();
                }
                passed++;
                perProject[project] = (count.Passed + 1, count.Failed);
                if (list) Console.WriteLine("pass  " + name);
            }
            catch (Exception caught)
            {
                failed++;
                perProject[project] = (count.Passed, count.Failed + 1);
                var inner = caught is TargetInvocationException { InnerException: { } e } ? e : caught;
                Console.WriteLine("FAIL  " + name + "\n      " + inner.GetType().Name + ": " + inner.Message.Replace("\n", "\n      "));
            }
        }
    }
}
// One line per test project, to hold against the "Passed!" lines of CI.
foreach (var (project, count) in perProject)
{
    Console.WriteLine($"{project}: passed {count.Passed}, failed {count.Failed}");
}
Console.WriteLine($"passed {passed}, failed {failed}");
return failed == 0 ? 0 : 1;
