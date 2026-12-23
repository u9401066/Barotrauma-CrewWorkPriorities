// 2.26.0 (H3): CWP compiled before the round. LuaCs loads mods collectible, and .NET compiles such code fully the first time each
// method runs (no quick first version: dotnet/runtime v8.0.0, src/coreclr/vm/codeversion.cpp, CodeVersionManager::
// IsMethodSupported), on the thread that runs it: the game's. Once is also the limit: a small game method that is put into a CWP
// method's code stays there as it was, so nothing may be compiled before the other mods have patched the game (who starts it when:
// CrewWorkPrioritiesPlugin.StartWarmUp; what comes later still: CompatReport).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Compiles this assembly's methods on two background threads below normal priority, the largest first, so a short lobby loses
    /// only the small ones. It runs none of them, and no static constructor either. An ordinary object, held by the plugin that is
    /// loaded; it goes on while the round loads and runs, because what it leaves is compiled in the round, on the game's thread.
    /// Its threads touch nothing of CWP but this object, and nothing they do can reach the game as an exception.
    /// </summary>
    internal sealed class WarmUp
    {
        /// <summary>How many threads.</summary>
        private const int Threads = 2;
        /// <summary>How long <see cref="Stop"/> waits for them, ms (each is done with the method it is at in a few).</summary>
        private const int StopWait = 500;

        /// <summary>A type (with what is nested in it) that comes last.</summary>
        private readonly Type last;
        /// <summary>The threads started so far; also the lock between a start and the stop.</summary>
        private readonly List<Thread> threads = new List<Thread>();
        /// <summary>Since the start.</summary>
        private readonly Stopwatch clock = new Stopwatch();
        /// <summary>What to compile, in order (empty: not listed yet, or all done).</summary>
        private volatile MethodBase[] methods = Array.Empty<MethodBase>();
        /// <summary>The mod is unloaded.</summary>
        private volatile bool stop;
        /// <summary>Methods in all, the next one to take, done, and of those not compiled; the threads at work.</summary>
        private int all, next, done, failed, working;
        /// <summary>Milliseconds it took (0: not finished).</summary>
        private long took;
        /// <summary>The finish was told.</summary>
        private bool told;

        /// <summary>Nothing starts before <see cref="Start"/>. <paramref name="last"/>: a type whose methods come last.</summary>
        internal WarmUp(Type last) => this.last = last;

        /// <summary>Methods done so far, and all of them (0: not listed yet).</summary>
        internal (int Done, int All) Progress => (Volatile.Read(ref done), Volatile.Read(ref all));

        /// <summary>Starts the first thread and returns at once.</summary>
        internal void Start()
        {
            clock.Start();
            Run(First);
        }

        /// <summary>A thread that only gets what the game leaves over, and that never keeps a closing program alive.</summary>
        private void Run(ThreadStart body)
        {
            lock (threads)
            {
                if (stop) { return; }
                var thread = new Thread(body) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "CWP warm-up" };
                Interlocked.Increment(ref working);
                try { thread.Start(); }
                catch (Exception) { Interlocked.Decrement(ref working); throw; }
                threads.Add(thread);
            }
        }

        /// <summary>The first thread makes the list, starts the others and works beside them.</summary>
        private void First()
        {
            try
            {
                var list = List();
                Volatile.Write(ref all, list.Length);
                methods = list;
                for (int i = 1; i < Threads; i++) { Run(Work); }
            }
            catch (Exception) { /* no list or no second thread: what there is gets done, the rest compiles when it first runs */ }
            Work();
        }

        /// <summary>Takes the next method until none is left, or the mod is unloaded. The last thread out notes the time.</summary>
        private void Work()
        {
            var list = methods;
            while (!stop)
            {
                int i = Interlocked.Increment(ref next) - 1;
                if (i >= list.Length) { break; }
                try { RuntimeHelpers.PrepareMethod(list[i].MethodHandle); }
                catch (Exception) { Interlocked.Increment(ref failed); }
                Interlocked.Increment(ref done);
            }
            if (Interlocked.Decrement(ref working) > 0) { return; }
            methods = Array.Empty<MethodBase>();
            Volatile.Write(ref took, Math.Max(1L, clock.ElapsedMilliseconds));
        }

        /// <summary>
        /// Every method with a body, the largest first, those of <see cref="last"/> at the end: reflection only. Left out are generic
        /// ones (there is one per use, made then) and static constructors. A type that can't be read is skipped.
        /// </summary>
        private MethodBase[] List()
        {
            const BindingFlags every = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var found = new List<(bool Late, int Size, MethodBase Method)>();
            foreach (var type in Types())
            {
                if (stop) { break; }
                if (type == null || type.IsInterface || type.ContainsGenericParameters) { continue; }
                try
                {
                    bool late = Outermost(type) == last;
                    foreach (var method in type.GetMembers(every).OfType<MethodBase>())
                    {
                        if (method.IsAbstract || method.ContainsGenericParameters || (method.IsStatic && method.IsConstructor)) { continue; }
                        if (method.GetMethodBody()?.GetILAsByteArray() is { Length: > 0 } code) { found.Add((late, code.Length, method)); }
                    }
                }
                catch (Exception) { /* not readable in this game version: its methods compile when they first run */ }
            }
            return found.OrderBy(f => f.Late).ThenByDescending(f => f.Size).Select(f => f.Method).ToArray();
        }

        /// <summary>The assembly's types, those that can be loaded.</summary>
        private static Type[] Types()
        {
            try { return typeof(WarmUp).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types; }
        }

        /// <summary>The type this one is nested in, all the way out.</summary>
        private static Type Outermost(Type type)
        {
            while (type.DeclaringType != null) { type = type.DeclaringType; }
            return type;
        }

        /// <summary>True once, on the game's thread, when the threads are done: how many methods, how many of them not compiled, seconds.</summary>
        internal bool Finished(out int count, out int missed, out double seconds)
        {
            long ms = Volatile.Read(ref took);
            count = Volatile.Read(ref done);
            missed = Volatile.Read(ref failed);
            seconds = ms / 1000.0;
            if (told || ms == 0 || stop) { return false; }
            told = true;
            return true;
        }

        /// <summary>
        /// The mod is unloaded: no thread takes another method, and this waits for the ones they are at (the assembly can't go before;
        /// one that takes longer than <see cref="StopWait"/> in all ends by itself).
        /// </summary>
        internal void Stop()
        {
            stop = true;
            Thread[] running;
            lock (threads) { running = threads.ToArray(); }
            long until = Environment.TickCount64 + StopWait;
            foreach (var thread in running) { thread.Join((int)Math.Max(0L, until - Environment.TickCount64)); }
        }
    }
}
