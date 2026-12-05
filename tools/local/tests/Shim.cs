// A minimal stand in for xunit, only for running the repository's tests in a workspace that
// cannot reach nuget. CI runs the real xunit.
using System.Collections;
namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method)] public class FactAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TheoryAttribute : FactAttribute { }
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InlineDataAttribute(params object?[]? data) : Attribute { public object?[] Data { get; } = data ?? [null]; }
    public sealed class AssertException(string message) : Exception(message);

    public static class Assert
    {
        private static string Show(object? value) => value switch
        {
            null => "null",
            string text => "\"" + text + "\"",
            IEnumerable sequence => "[" + string.Join(", ", sequence.Cast<object?>().Select(Show)) + "]",
            _ => value.ToString() ?? "",
        };

        private static bool Alike(object? expected, object? actual)
        {
            if (expected is null || actual is null) return expected is null && actual is null;
            if (expected is string || actual is string) return Equals(expected, actual);
            if (expected is IEnumerable left && actual is IEnumerable right)
            {
                var a = left.Cast<object?>().ToArray(); var b = right.Cast<object?>().ToArray();
                return a.Length == b.Length && a.Zip(b).All(pair => Alike(pair.First, pair.Second));
            }
            return Equals(expected, actual);
        }

        public static void Equal<T>(T expected, T actual)
        { if (!Alike(expected, actual)) throw new AssertException($"Equal failed.\n  expected: {Show(expected)}\n  actual:   {Show(actual)}"); }
        public static void Equal<T>(IEnumerable<T>? expected, IEnumerable<T>? actual)
        { if (!Alike(expected, actual)) throw new AssertException($"Equal failed.\n  expected: {Show(expected)}\n  actual:   {Show(actual)}"); }
        public static void NotEqual<T>(T expected, T actual)
        { if (Alike(expected, actual)) throw new AssertException($"NotEqual failed: both are {Show(actual)}"); }
        public static void True(bool condition) => True(condition, null);
        public static void False(bool condition) => False(condition, null);
        public static void True(bool condition, string? message) { if (!condition) throw new AssertException("True failed. " + message); }
        public static void False(bool condition, string? message) { if (condition) throw new AssertException("False failed. " + message); }
        public static void Null(object? value) { if (value is not null) throw new AssertException($"Null failed: {Show(value)}"); }
        public static void NotNull(object? value) { if (value is null) throw new AssertException("NotNull failed."); }
        public static void Empty(IEnumerable collection)
        { var items = collection.Cast<object?>().ToArray(); if (items.Length != 0) throw new AssertException($"Empty failed: {Show(items)}"); }
        public static void StartsWith(string expected, string? actual)
        { if (actual is null || !actual.StartsWith(expected, StringComparison.Ordinal)) throw new AssertException($"StartsWith failed.\n  expected start: {Show(expected)}\n  actual: {Show(actual)}"); }
        public static void EndsWith(string expected, string? actual)
        { if (actual is null || !actual.EndsWith(expected, StringComparison.Ordinal)) throw new AssertException($"EndsWith failed.\n  expected end: {Show(expected)}\n  actual: {Show(actual)}"); }
        public static void Contains(string expected, string? actual)
        { if (actual is null || !actual.Contains(expected, StringComparison.Ordinal)) throw new AssertException($"Contains failed.\n  expected part: {Show(expected)}\n  actual: {Show(actual)}"); }
        public static void DoesNotContain(string expected, string? actual)
        { if (actual is not null && actual.Contains(expected, StringComparison.Ordinal)) throw new AssertException($"DoesNotContain failed: {Show(expected)} is in {Show(actual)}"); }
        public static void Contains<T>(T expected, IEnumerable<T> collection)
        { if (!collection.Any(item => Alike(expected, item))) throw new AssertException($"Contains failed: {Show(expected)} not in {Show(collection)}"); }
        public static void DoesNotContain<T>(T expected, IEnumerable<T> collection)
        { if (collection.Any(item => Alike(expected, item))) throw new AssertException($"DoesNotContain failed: {Show(expected)} is in the collection"); }
        public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter)
        { if (!collection.Any(item => filter(item))) throw new AssertException($"Contains failed: no item matches. Items: {Show(collection)}"); }
        public static void DoesNotContain<T>(IEnumerable<T> collection, Predicate<T> filter)
        { var hit = collection.Where(item => filter(item)).ToArray(); if (hit.Length > 0) throw new AssertException($"DoesNotContain failed: {Show(hit)} matches"); }
        public static T Single<T>(IEnumerable<T> collection)
        { var items = collection.ToArray(); if (items.Length != 1) throw new AssertException($"Single failed: {items.Length} items. {Show(items)}"); return items[0]; }
        public static T Single<T>(IEnumerable<T> collection, Predicate<T> filter)
        { var items = collection.Where(item => filter(item)).ToArray(); if (items.Length != 1) throw new AssertException($"Single failed: {items.Length} items match. All: {Show(collection)}"); return items[0]; }
        public static void All<T>(IEnumerable<T> collection, Action<T> action) { foreach (var item in collection.ToArray()) action(item); }
        public static void NotEmpty(IEnumerable collection)
        { if (!collection.Cast<object?>().Any()) throw new AssertException("NotEmpty failed: the collection is empty."); }
        public static void Same(object? expected, object? actual)
        { if (!ReferenceEquals(expected, actual)) throw new AssertException($"Same failed.\n  expected: {Show(expected)}\n  actual:   {Show(actual)}"); }
        public static void InRange<T>(T actual, T low, T high) where T : IComparable<T>
        { if (actual.CompareTo(low) < 0 || actual.CompareTo(high) > 0) throw new AssertException($"InRange failed: {Show(actual)} is not in [{Show(low)}, {Show(high)}]"); }
        public static void Subset<T>(ISet<T> expectedSuperset, ISet<T> actual)
        { if (!actual.IsSubsetOf(expectedSuperset)) throw new AssertException($"Subset failed: {Show(actual.Except(expectedSuperset))} not in the superset"); }
        public static void Matches(System.Text.RegularExpressions.Regex pattern, string? actual)
        { if (actual is null || !pattern.IsMatch(actual)) throw new AssertException($"Matches failed.\n  pattern: {Show(pattern.ToString())}\n  actual: {Show(actual)}"); }
        public static void DoesNotMatch(string pattern, string? actual)
        { if (actual is not null && System.Text.RegularExpressions.Regex.IsMatch(actual, pattern)) throw new AssertException($"DoesNotMatch failed.\n  pattern: {Show(pattern)}\n  actual: {Show(actual)}"); }
        public static void Matches(string pattern, string? actual)
        { if (actual is null || !System.Text.RegularExpressions.Regex.IsMatch(actual, pattern)) throw new AssertException($"Matches failed.\n  pattern: {Show(pattern)}\n  actual: {Show(actual)}"); }
        public static T ThrowsAny<T>(Action action) where T : Exception
        {
            try { action(); } catch (T expected) { return expected; }
            catch (Exception other) { throw new AssertException($"ThrowsAny failed: expected {typeof(T).Name}, got {other.GetType().Name}: {other.Message}"); }
            throw new AssertException($"ThrowsAny failed: expected {typeof(T).Name}, nothing was thrown");
        }
        public static async Task<T> ThrowsAnyAsync<T>(Func<Task> action) where T : Exception
        {
            try { await action(); } catch (T expected) { return expected; }
            catch (Exception other) { throw new AssertException($"ThrowsAnyAsync failed: expected {typeof(T).Name}, got {other.GetType().Name}: {other.Message}"); }
            throw new AssertException($"ThrowsAnyAsync failed: expected {typeof(T).Name}, nothing was thrown");
        }
        public static T Throws<T>(Action action) where T : Exception
        {
            try { action(); } catch (T expected) when (expected.GetType() == typeof(T)) { return expected; }
            catch (Exception other) { throw new AssertException($"Throws failed: expected {typeof(T).Name}, got {other.GetType().Name}: {other.Message}"); }
            throw new AssertException($"Throws failed: expected {typeof(T).Name}, nothing was thrown");
        }
        public static T Throws<T>(Func<object?> action) where T : Exception => Throws<T>(() => { action(); });
        public static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
        {
            try { await action(); } catch (T expected) when (expected.GetType() == typeof(T)) { return expected; }
            catch (Exception other) { throw new AssertException($"ThrowsAsync failed: expected {typeof(T).Name}, got {other.GetType().Name}: {other.Message}"); }
            throw new AssertException($"ThrowsAsync failed: expected {typeof(T).Name}, nothing was thrown");
        }
    }
}
