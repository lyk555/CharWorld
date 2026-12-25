using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AOT
{
    /// <summary>Marks a method native code calls back, so IL2CPP keeps a native entry for it (matched by name).</summary>
    [AttributeUsage(AttributeTargets.Method)]
    sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }
}

namespace GenerationGame.Lua
{
    /// <summary>How much a script may take.</summary>
    public sealed class LuaLimits
    {
        /// <summary>Memory the state may hold, in bytes; 0: no limit.</summary>
        public long MemoryBytes = 256L * 1024 * 1024;
        /// <summary>How often the clock is looked at, in instructions.</summary>
        public int CheckEveryInstructions = 1000;
        /// <summary>The most instructions a run may take (counted every CheckEveryInstructions: the same on every machine); 0: no limit.</summary>
        public long Steps;
    }

    /// <summary>What a run gave.</summary>
    public sealed class LuaResult
    {
        public bool Ok;
        /// <summary>The first value the chunk returned, as text (tostring); empty for none.</summary>
        public string Value = "";
        /// <summary>The error with where it happened ("story.lua:12: ..."), and the traceback when there is one.</summary>
        public string Error = "";
        public bool TimedOut;
        public bool OutOfMemory;
        /// <summary>Where a stopped script was: "chunk:line"; empty when it was not stopped.</summary>
        public string StoppedAt = "";
        /// <summary>What print wrote, a line each call.</summary>
        public string Output = "";
    }

    /// <summary>
    /// Lua 5.4 for code the game does not trust (a story's source, a scene's atmosphere script): only the safe libraries (base
    /// without files and binary chunks, string without dump, table, math, utf8, coroutine), a memory limit, and a time limit that
    /// stops a run at the line it is on. Nothing in it reaches files, the network, the operating system or the host, except the
    /// functions the host registers.
    ///
    /// Native Lua raises errors with longjmp, which must never cross managed frames. So the host's functions never raise one
    /// themselves: they return (ok, value) and a Lua wrapper raises; the time limit yields from the count hook (which returns
    /// normally) and the run, a coroutine, is then abandoned; the allocator refuses by returning null.
    /// </summary>
    public sealed class LuaSandbox : IDisposable
    {
        /// <summary>A function the host offers to scripts: the arguments as text, numbers, booleans or null; the result likewise.</summary>
        public delegate object HostFunction(object[] arguments);

        /// <summary>Thrown by a host function to fail the script's call with this message.</summary>
        public sealed class HostError : Exception
        {
            public HostError(string message) : base(message) { }
        }

        sealed class Memory
        {
            public long Used;
            public long Limit;
            // Only while the script itself runs. Native Lua raises a refused allocation with longjmp: in the host's own calls on
            // the state (outside a protected run) that ends in a panic, and inside a host function it would cross managed frames.
            // So the host's calls and its functions are never refused.
            public volatile bool Enforce;
        }

        static readonly Dictionary<IntPtr, LuaSandbox> ByState = new Dictionary<IntPtr, LuaSandbox>();
        static readonly LuaAlloc AllocDelegate = Allocate;
        static readonly LuaHookFunction HookDelegate = Hook;
        static readonly LuaFunction PrintDelegate = Print;
        static readonly LuaFunction HostDelegate = CallHost;

        readonly LuaState _lua;
        readonly Memory _memory;
        GCHandle _memoryHandle;
        readonly LuaLimits _limits;
        readonly List<HostFunction> _hostFunctions = new List<HostFunction>();
        readonly StringBuilder _output = new StringBuilder();
        long _deadline;
        long _steps;
        bool _stopped;
        string _stoppedAt = "";
        // The thread whose host function call is running (CallerFrames); zero outside one.
        IntPtr _hostCaller;

        const string Prelude = @"
local hostprint, tostring, select, concat = ...
print = function(...)
  local parts = {}
  for i = 1, select('#', ...) do parts[i] = tostring((select(i, ...))) end
  hostprint(concat(parts, '\t'))
end
io, os, package, debug, dofile, loadfile, require = nil, nil, nil, nil, nil, nil, nil
string.dump = nil
local rawload = load
-- An env left out stays left out: an explicit nil would make the chunk's _ENV nil.
load = function(chunk, name, mode, ...) return rawload(chunk, name, 't', ...) end
";

        public LuaSandbox(LuaLimits limits = null)
        {
            _limits = limits ?? new LuaLimits();
            _memory = new Memory { Limit = _limits.MemoryBytes };
            _memoryHandle = GCHandle.Alloc(_memory);
            // Scripts and the host's strings are UTF-8 (KeraLua's default is ASCII, which turns Chinese into "?").
            _lua = new LuaState(AllocDelegate, GCHandle.ToIntPtr(_memoryHandle)) { Encoding = Encoding.UTF8 };
            lock (ByState)
                ByState[_lua.Handle] = this;
            _lua.OpenLibs();
            _lua.LoadString(Prelude, "=prelude");
            _lua.PushCFunction(PrintDelegate);
            _lua.GetGlobal("tostring");
            _lua.GetGlobal("select");
            _lua.GetGlobal("table");
            _lua.GetField(-1, "concat");
            _lua.Remove(-2);
            if (_lua.PCall(4, 0, 0) != LuaStatus.OK)
                throw new InvalidOperationException("Lua prelude failed: " + _lua.ToString(-1));
        }

        /// <summary>Memory the state holds now, in bytes.</summary>
        public long MemoryUsed => Interlocked.Read(ref _memory.Used);

        /// <summary>
        /// Offers a host function to scripts as a global. It runs on the thread that runs the script; what it throws as HostError
        /// fails the script's call with its message, anything else with the exception's message.
        /// </summary>
        public void Register(string name, HostFunction function)
        {
            int id = _hostFunctions.Count;
            _hostFunctions.Add(function);
            const string wrapper = @"
local call, id, error, unpack = ...
return function(...)
  local result = table.pack(call(id, ...))
  if not result[1] then error(result[2], 2) end
  return result[2]
end";
            _lua.LoadString(wrapper, "=host");
            _lua.PushCFunction(HostDelegate);
            _lua.PushInteger(id);
            _lua.GetGlobal("error");
            _lua.GetGlobal("table");
            _lua.GetField(-1, "unpack");
            _lua.Remove(-2);
            if (_lua.PCall(4, 1, 0) != LuaStatus.OK)
                throw new InvalidOperationException("Lua host wrapper failed: " + _lua.ToString(-1));
            _lua.SetGlobal(name);
        }

        /// <summary>One Lua function on the stack: its chunk ("=story.lua"), the chunk as an error names it ("story.lua") and the line it is at (0 or less when none).</summary>
        public sealed class LuaFrame
        {
            public string Source = "", ShortSource = "";
            public int Line;
        }

        /// <summary>
        /// While a host function runs (on its thread): the functions that led to the call, innermost first, the host function's own
        /// wrapper left out. Empty outside a host function. For a host that says where in a script it was called from (a story's
        /// source names the file and line of every entry it builds).
        /// </summary>
        public IReadOnlyList<LuaFrame> CallerFrames()
        {
            var frames = new List<LuaFrame>();
            if (_hostCaller == IntPtr.Zero)
                return frames;
            var lua = LuaState.FromIntPtr(_hostCaller);
            var ar = new LuaDebug();
            // Level 0 is the host's native entry, level 1 its Lua wrapper (Register).
            for (int level = 2; lua.GetStack(level, ref ar) != 0; ++level)
            {
                lua.GetInfo("Sl", ref ar);
                frames.Add(new LuaFrame { Source = ar.Source ?? "", ShortSource = ar.ShortSource ?? "", Line = ar.CurrentLine });
            }
            return frames;
        }

        /// <summary>Puts the first `count` numbers of an array into a global table, 1 the first (between runs): many at once, where calls would be dear.</summary>
        public void SetNumbers(string name, float[] values, int count)
        {
            _lua.GetGlobal(name);
            if (!_lua.IsTable(-1))
            {
                _lua.Pop(1);
                _lua.CreateTable(count, 0);
                _lua.PushCopy(-1);
                _lua.SetGlobal(name);
            }
            for (int i = 0; i < count; ++i)
            {
                _lua.PushNumber(values[i]);
                _lua.RawSetInteger(-2, i + 1);
            }
            _lua.Pop(1);
        }

        /// <summary>Reads a global table's numbers back (what is none is 0); false when there is no such table.</summary>
        public bool GetNumbers(string name, float[] into, int count)
        {
            _lua.GetGlobal(name);
            bool there = _lua.IsTable(-1);
            for (int i = 0; there && i < count; ++i)
            {
                _lua.RawGetInteger(-1, i + 1);
                into[i] = (float)_lua.ToNumber(-1);
                _lua.Pop(1);
            }
            _lua.Pop(1);
            return there;
        }

        /// <summary>While a host function runs: the run's time limit that much later (what the host did took long, not the script).</summary>
        public void Later(TimeSpan by)
        {
            if (_deadline != long.MaxValue)
                _deadline += (long)(by.TotalSeconds * Stopwatch.Frequency);
        }

        /// <summary>Runs a chunk; the state (its globals) stays for the next run.</summary>
        public LuaResult Run(string code, string chunkName, double timeoutSeconds)
        {
            _output.Clear();
            _stopped = false;
            _steps = 0;
            _stoppedAt = "";
            var result = new LuaResult();
            int top = _lua.GetTop();
            var thread = _lua.NewThread();
            try
            {
                var load = thread.LoadString(code ?? "", "=" + chunkName);
                if (load != LuaStatus.OK)
                {
                    result.Error = thread.ToString(-1);
                    return result;
                }
                _deadline = timeoutSeconds > 0
                    ? Stopwatch.GetTimestamp() + (long)(timeoutSeconds * Stopwatch.Frequency)
                    : long.MaxValue;
                thread.SetHook(HookDelegate, LuaHookMask.Count, Math.Max(1, _limits.CheckEveryInstructions));
                LuaStatus status;
                int results;
                _memory.Enforce = true;
                try
                {
                    status = thread.Resume(null, 0, out results);
                }
                finally
                {
                    _memory.Enforce = false;
                }
                thread.SetHook(null, 0, 0);
                if (status == LuaStatus.Yield && _stopped)
                {
                    result.TimedOut = true;
                    result.StoppedAt = _stoppedAt;
                    result.Error = timeoutSeconds > 0 ? $"{_stoppedAt}: the script ran past its time limit of {timeoutSeconds:0.##} s and was stopped"
                        : $"{_stoppedAt}: it took more than {_limits.Steps} steps and was stopped (a loop that does not end?)";
                }
                else if (status == LuaStatus.Yield)
                    result.Error = "attempt to yield from outside a coroutine";
                else if (status != LuaStatus.OK)
                {
                    result.OutOfMemory = status == LuaStatus.ErrMem;
                    string message = thread.ToString(-1) ?? "";
                    if (result.OutOfMemory)
                        message = $"not enough memory: the script holds more than its limit of {_limits.MemoryBytes / (1024 * 1024)} MB";
                    // (The message is put before it here: handed to native Lua it would go through the system's code page, not UTF-8.)
                    _lua.Traceback(thread, null, 0);
                    result.Error = message + "\n" + _lua.ToString(-1);
                    _lua.Pop(1);
                }
                else
                {
                    result.Ok = true;
                    if (results > 0)
                    {
                        thread.GetGlobal("tostring");
                        thread.PushCopy(-1 - results);
                        thread.Call(1, 1);
                        result.Value = thread.ToString(-1) ?? "";
                    }
                }
                return result;
            }
            finally
            {
                result.Output = _output.ToString();
                // The run's coroutine goes with what it held, finished or abandoned.
                _lua.SetTop(top);
                _lua.GarbageCollector(LuaGC.Collect, 0);
            }
        }

        [AOT.MonoPInvokeCallback(typeof(LuaAlloc))]
        static IntPtr Allocate(IntPtr userData, IntPtr pointer, UIntPtr oldSize, UIntPtr newSize)
        {
            var memory = (Memory)GCHandle.FromIntPtr(userData).Target;
            // A new block's oldSize says what kind of object it is, not a size.
            long old = pointer == IntPtr.Zero ? 0 : (long)oldSize.ToUInt64();
            long wanted = (long)newSize.ToUInt64();
            if (wanted == 0)
            {
                if (pointer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(pointer);
                    Interlocked.Add(ref memory.Used, -old);
                }
                return IntPtr.Zero;
            }
            if (memory.Enforce && memory.Limit > 0 && Interlocked.Read(ref memory.Used) - old + wanted > memory.Limit)
                return IntPtr.Zero;
            IntPtr block = pointer == IntPtr.Zero ? Marshal.AllocHGlobal((IntPtr)wanted) : Marshal.ReAllocHGlobal(pointer, (IntPtr)wanted);
            if (block != IntPtr.Zero)
                Interlocked.Add(ref memory.Used, wanted - old);
            return block;
        }

        static LuaSandbox Of(IntPtr state)
        {
            var main = LuaState.FromIntPtr(state).MainThread.Handle;
            lock (ByState)
                return ByState.TryGetValue(main, out var sandbox) ? sandbox : null;
        }

        [AOT.MonoPInvokeCallback(typeof(LuaHookFunction))]
        static void Hook(IntPtr state, IntPtr debug)
        {
            var sandbox = Of(state);
            if (sandbox == null)
                return;
            sandbox._steps += sandbox._limits.CheckEveryInstructions;
            bool many = sandbox._limits.Steps > 0 && sandbox._steps >= sandbox._limits.Steps;
            if (!many && Stopwatch.GetTimestamp() < sandbox._deadline)
                return;
            var lua = LuaState.FromIntPtr(state);
            lua.GetInfo("Sl", debug);
            var where = LuaDebug.FromIntPtr(debug);
            sandbox._stopped = true;
            sandbox._stoppedAt = where.CurrentLine > 0 ? $"{where.ShortSource}:{where.CurrentLine}" : where.ShortSource;
            // A count hook may yield: lua_yield returns here, and the yield happens after the hook, in native code.
            lua.Yield(0);
        }

        [AOT.MonoPInvokeCallback(typeof(LuaFunction))]
        static int Print(IntPtr state)
        {
            var sandbox = Of(state);
            using (HostCall.Begin(sandbox))
            {
                var lua = LuaState.FromIntPtr(state);
                sandbox?._output.Append(lua.ToString(1, false) ?? "").Append('\n');
                return 0;
            }
        }

        /// <summary>The script's memory limit off while a host function runs (see Memory.Enforce).</summary>
        struct HostCall : IDisposable
        {
            Memory _memory;
            bool _was;

            public static HostCall Begin(LuaSandbox sandbox)
            {
                var call = new HostCall { _memory = sandbox?._memory };
                if (call._memory != null)
                {
                    call._was = call._memory.Enforce;
                    call._memory.Enforce = false;
                }
                return call;
            }

            public void Dispose()
            {
                if (_memory != null)
                    _memory.Enforce = _was;
            }
        }

        static object ToValue(LuaState lua, int index)
        {
            switch (lua.Type(index))
            {
                case LuaType.Nil: return null;
                case LuaType.Boolean: return lua.ToBoolean(index);
                case LuaType.Number: return lua.IsInteger(index) ? (object)lua.ToInteger(index) : lua.ToNumber(index);
                case LuaType.String: return lua.ToString(index, false);
                default: return null;
            }
        }

        static void Push(LuaState lua, object value)
        {
            switch (value)
            {
                case null: lua.PushNil(); break;
                case bool b: lua.PushBoolean(b); break;
                case string s: lua.PushString(s); break;
                case int i: lua.PushInteger(i); break;
                case long l: lua.PushInteger(l); break;
                case float f: lua.PushNumber(f); break;
                case double d: lua.PushNumber(d); break;
                default: lua.PushString(value.ToString()); break;
            }
        }

        // Called through the Lua wrapper Register made: (id, ...) -> ok, value-or-message. Never raises.
        [AOT.MonoPInvokeCallback(typeof(LuaFunction))]
        static int CallHost(IntPtr state)
        {
            var lua = LuaState.FromIntPtr(state);
            var sandbox = Of(state);
            using var host = HostCall.Begin(sandbox);
            int id = (int)lua.ToInteger(1);
            int count = lua.GetTop() - 1;
            var arguments = new object[count];
            for (int i = 0; i < count; ++i)
                arguments[i] = ToValue(lua, i + 2);
            object value;
            IntPtr caller = sandbox?._hostCaller ?? IntPtr.Zero;
            try
            {
                if (sandbox == null || id < 0 || id >= sandbox._hostFunctions.Count)
                    throw new HostError("no such host function");
                sandbox._hostCaller = state;
                value = sandbox._hostFunctions[id](arguments);
            }
            catch (Exception e)
            {
                lua.PushBoolean(false);
                lua.PushString(e.Message);
                return 2;
            }
            finally
            {
                if (sandbox != null)
                    sandbox._hostCaller = caller;
            }
            lua.PushBoolean(true);
            Push(lua, value);
            return 2;
        }

        public void Dispose()
        {
            if (!_memoryHandle.IsAllocated)
                return;
            lock (ByState)
                ByState.Remove(_lua.Handle);
            _lua.Close();
            _memoryHandle.Free();
        }
    }
}
