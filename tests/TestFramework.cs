// Dependency-free mini test framework (no .NET SDK or NuGet needed).
// Every public static method marked [Test] is a test. Exits with code 1 if any test fails.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace MonitorAutoRotate.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    public class TestAttribute : Attribute { }

    public class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void True(bool condition, string message)
        {
            if (!condition) throw new AssertionException(message);
        }

        public static void False(bool condition, string message) { True(!condition, message); }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new AssertionException(string.Format("{0}: expected <{1}> but got <{2}>", what, expected, actual));
        }

        public static void Throws<TEx>(Action action, string what) where TEx : Exception
        {
            try { action(); }
            catch (TEx) { return; }
            catch (Exception ex) { throw new AssertionException(what + ": expected " + typeof(TEx).Name + " but got " + ex.GetType().Name); }
            throw new AssertionException(what + ": expected " + typeof(TEx).Name + " and nothing was thrown");
        }
    }

    public static class TestRunner
    {
        public static int Main()
        {
            var tests = Assembly.GetExecutingAssembly().GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name)
                .ToList();

            int passed = 0;
            var failures = new List<string>();
            foreach (MethodInfo m in tests)
            {
                string name = m.DeclaringType.Name + "." + m.Name;
                try
                {
                    m.Invoke(null, null);
                    passed++;
                    Console.WriteLine("  OK    " + name);
                }
                catch (TargetInvocationException tie)
                {
                    Exception e = tie.InnerException ?? tie;
                    failures.Add(name + ": " + e.Message);
                    Console.WriteLine("  FAIL  " + name + "\n        " + e.Message);
                }
            }
            Console.WriteLine();
            Console.WriteLine("{0} tests: {1} passed, {2} failed", tests.Count, passed, failures.Count);
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
