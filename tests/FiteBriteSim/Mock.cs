using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Remoting;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;

/// <summary>A stand-in for one game interface (a block, a grid, a screen...). O is what the script gets.
/// A property reads and writes V; a method or a computed getter ("get_Name") comes from F; everything else returns the default of its type.</summary>
public class P : RealProxy, IRemotingTypeInfo
{
    /// <summary>Values of the properties, by name.</summary>
    public readonly Dictionary<string, object> V = new Dictionary<string, object>();
    /// <summary>Methods and getters that compute. Overloads share one entry: look at the arguments. An out argument is set in the array.
    /// F["set_Name"] sees a write, which counts in Writes and Log as well.</summary>
    public readonly Dictionary<string, Func<object[], object>> F = new Dictionary<string, Func<object[], object>>();
    /// <summary>How many times the script called each method (no properties).</summary>
    public readonly Dictionary<string, int> Calls = new Dictionary<string, int>();
    /// <summary>Names of the written properties, in order.</summary>
    public readonly List<string> Log = new List<string>();
    /// <summary>How many times the script wrote a property.</summary>
    public int Writes { get { return Log.Count; } }
    /// <summary>The script has asked it or told it something; a test clears it to see what one run touches.</summary>
    public bool Used;

    readonly Type _type;
    readonly object _proxy;

    public P(Type type) : base(type) { _type = type; _proxy = GetTransparentProxy(); }

    /// <summary>The object to hand to the script; the same one every time.</summary>
    public object O { get { return _proxy; } }

    /// <summary>The mock behind an object that the script or a test holds; null when it is no mock.</summary>
    public static P Of(object o) { return o == null || !RemotingServices.IsTransparentProxy(o) ? null : RemotingServices.GetRealProxy(o) as P; }

    /// <summary>V[name] as T, or the default when nobody set it.</summary>
    public T Get<T>(string name) { object v; return V.TryGetValue(name, out v) ? (T)Fit(v, typeof(T)) : default(T); }

    public int Count(string method) { int n; Calls.TryGetValue(method, out n); return n; }

    public string TypeName { get; set; }
    public bool CanCastTo(Type to, object o) { return to.IsAssignableFrom(_type); }
    public override string ToString() { return _type.Name + " " + Get<string>("CustomName"); }

    public override IMessage Invoke(IMessage message)
    {
        var call = (IMethodCallMessage)message;
        Used = true;
        var args = call.Args;
        try
        {
            object result = Answer(call.MethodName, args, ((MethodInfo)call.MethodBase).ReturnType);
            return new ReturnMessage(result, args, args.Length, call.LogicalCallContext, call);
        }
        catch (Exception e) { return new ReturnMessage(e, call); }     // the script sees the exception that a mock throws
    }

    object Answer(string name, object[] args, Type returns)
    {
        object result = null;
        Func<object[], object> f;
        F.TryGetValue(name, out f);
        if (name.StartsWith("set_"))
        {
            Log.Add(name.Substring(4));
            if (f != null) f(args); else V[name.Substring(4)] = args[0];
            return null;
        }
        bool getter = name.StartsWith("get_");
        if (!getter) Calls[name] = Count(name) + 1;
        if (f != null) result = f(args);
        else if (getter && V.TryGetValue(name.Substring(4), out result)) { }
        else if (name == "Equals") result = ReferenceEquals(O, args[0]);
        else if (name == "GetHashCode") result = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        else if (name == "GetType") result = _type;
        else if (name == "ToString" || returns == typeof(string)) result = name == "ToString" ? ToString() : "";
        return Fit(result, returns);
    }

    /// <summary>Lets a test write 1 for a float property; null becomes the default of a value type.</summary>
    static object Fit(object v, Type to)
    {
        if (to == typeof(void)) return null;
        if (v == null) return to.IsValueType ? Activator.CreateInstance(to) : null;
        return to.IsPrimitive && v.GetType() != to ? Convert.ChangeType(v, to) : v;
    }
}
