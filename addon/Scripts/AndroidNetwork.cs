#if ANDROID
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace TanukiBCL.Compatibility;

// Nebula Android snapshots only already-loaded assemblies for Roslyn. Network
// assemblies can exist in CoreCLR without being in that snapshot. Keep their
// types out of script metadata and use the running runtime's own implementations.
// Do not ship or load a desktop/other-version copy of a System.* assembly.
internal static class AndroidNetwork
{
    private static readonly ConcurrentDictionary<string, Type> types = new();
    private static readonly ConcurrentDictionary<string, byte> reported = new();
    internal static Action<string> Report = message => System.Console.Error.WriteLine(message);

    internal static Type Resolve(string assembly, string name)
    {
        string key = name + ", " + assembly;
        try
        {
            return types.GetOrAdd(key, _ => Assembly.Load(new AssemblyName(assembly)).GetType(name, true)!);
        }
        catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException || ex is BadImageFormatException)
        {
            string message = "[TanukiBCL] Network dependency unavailable: " + key + "; runtime=" + Environment.Version + "; " + ex.Message;
            if (reported.TryAdd(key, 0)) Report(message);
            // Existing endpoint error handling can disable just that endpoint.
            // No network type is resolved while roles are being registered.
            throw new IOException(message, ex);
        }
    }

    internal static object? Invoke(MethodBase method, object? target, params object?[] arguments)
    {
        try
        {
            return method is ConstructorInfo constructor ? constructor.Invoke(arguments) : method.Invoke(target, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            if (IsUnavailable(ex.InnerException)) throw Unavailable(method.DeclaringType!.FullName + "." + method.Name, ex.InnerException);
            // Preserve SocketException, cancellation and TLS authentication errors
            // so the existing callers' catch filters keep their original meaning.
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static bool IsUnavailable(Exception ex)
        => ex is PlatformNotSupportedException || ex is DllNotFoundException || ex is EntryPointNotFoundException ||
            ex is TypeInitializationException && ex.InnerException != null && IsUnavailable(ex.InnerException);
    private static IOException Unavailable(string api, Exception ex)
    {
        string message = "[TanukiBCL] Network capability unavailable: " + api + "; runtime=" + Environment.Version + "; " + ex.Message;
        if (reported.TryAdd(api, 0)) Report(message);
        return new IOException(message, ex);
    }

    internal static MethodInfo Method(Type type, string name, params Type[] parameters)
        => type.GetMethod(name, parameters) ?? throw new IOException("[TanukiBCL] Missing runtime network API: " + type.FullName + "." + name);
    internal static object Create(Type type, Type[] parameters, params object?[] arguments)
        => Invoke(type.GetConstructor(parameters) ?? throw new IOException("[TanukiBCL] Missing runtime network constructor: " + type.FullName), null, arguments)!;
    internal static object Get(object target, string property)
        => Invoke(target.GetType().GetProperty(property)?.GetMethod ?? throw new IOException("[TanukiBCL] Missing runtime network property: " + property), target)!;
    internal static void Set(object target, string property, object value)
        => Invoke(target.GetType().GetProperty(property)?.SetMethod ?? throw new IOException("[TanukiBCL] Missing runtime network property: " + property), target, value);

    internal static void EnsureTlsAvailable()
    {
        Resolve("System.Net.Security", "System.Net.Security.SslStream");
        Resolve("System.Net.Security", "System.Net.Security.SslServerAuthenticationOptions");
    }
    internal static Stream CreateTlsStream(Stream stream)
        => (Stream)Create(Resolve("System.Net.Security", "System.Net.Security.SslStream"), new[] { typeof(Stream), typeof(bool) }, stream, false);
    internal static async Task AuthenticateAsServerAsync(Stream stream, X509Certificate2 certificate, CancellationToken token)
    {
        Type optionsType = Resolve("System.Net.Security", "System.Net.Security.SslServerAuthenticationOptions");
        object options = Create(optionsType, Type.EmptyTypes);
        Set(options, "ServerCertificate", certificate);
        // Leave TLS versions, cipher policy and certificate callbacks at the same
        // secure runtime defaults as the direct SslStream path on Windows.
        try
        {
            await ((Task)Invoke(Method(stream.GetType(), "AuthenticateAsServerAsync", optionsType, typeof(CancellationToken)), stream, options, token)!).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsUnavailable(ex)) { throw Unavailable("TLS server", ex); }
    }
    internal static bool IsAuthenticationException(Exception ex)
    {
        for (Type? type = ex.GetType(); type != null; type = type.BaseType)
            if (type.FullName == "System.Security.Authentication.AuthenticationException") return true;
        return false;
    }
}

internal sealed class RuntimeSocket
{
    private readonly object socket;
    internal RuntimeSocket(object socket) { this.socket = socket; }
    public bool Blocking { set => AndroidNetwork.Set(socket, "Blocking", value); }
    public EndPoint LocalEndPoint => (EndPoint)AndroidNetwork.Get(socket, "LocalEndPoint");
}

internal sealed class RuntimeUdpClient : IDisposable
{
    private readonly object client;
    private readonly MethodInfo receive, send, available;
    public RuntimeSocket Client { get; }
    public int Available => (int)AndroidNetwork.Invoke(available, client)!;
    public RuntimeUdpClient(IPEndPoint endpoint)
    {
        Type type = AndroidNetwork.Resolve("System.Net.Sockets", "System.Net.Sockets.UdpClient");
        receive = AndroidNetwork.Method(type, "Receive", typeof(IPEndPoint).MakeByRefType());
        send = AndroidNetwork.Method(type, "Send", typeof(byte[]), typeof(int), typeof(IPEndPoint));
        available = type.GetProperty("Available")!.GetMethod!;
        client = AndroidNetwork.Create(type, new[] { typeof(IPEndPoint) }, endpoint);
        Client = new RuntimeSocket(AndroidNetwork.Get(client, "Client"));
    }
    public byte[] Receive(ref IPEndPoint endpoint)
    {
        object?[] arguments = { endpoint };
        var bytes = (byte[])AndroidNetwork.Invoke(receive, client, arguments)!;
        endpoint = (IPEndPoint)arguments[0]!;
        return bytes;
    }
    public int Send(byte[] bytes, int length, IPEndPoint endpoint)
        => (int)AndroidNetwork.Invoke(send, client, bytes, length, endpoint)!;
    public void Dispose() => ((IDisposable)client).Dispose();
}

internal sealed class RuntimeTcpListener
{
    private readonly object listener;
    private readonly MethodInfo accept;
    public EndPoint LocalEndpoint => (EndPoint)AndroidNetwork.Get(listener, "LocalEndpoint");
    public RuntimeTcpListener(IPAddress address, int port)
    {
        Type type = AndroidNetwork.Resolve("System.Net.Sockets", "System.Net.Sockets.TcpListener");
        accept = AndroidNetwork.Method(type, "AcceptTcpClientAsync", typeof(CancellationToken));
        listener = AndroidNetwork.Create(type, new[] { typeof(IPAddress), typeof(int) }, address, port);
    }
    public void Start(int backlog) => AndroidNetwork.Invoke(AndroidNetwork.Method(listener.GetType(), "Start", typeof(int)), listener, backlog);
    public void Stop() => AndroidNetwork.Invoke(AndroidNetwork.Method(listener.GetType(), "Stop"), listener);
    public async Task<RuntimeTcpClient> AcceptTcpClientAsync(CancellationToken token = default)
    {
        object pending = AndroidNetwork.Invoke(accept, listener, token)!;
        // The CancellationToken overload returns ValueTask<TcpClient> on .NET 6+.
        var task = (Task)AndroidNetwork.Invoke(AndroidNetwork.Method(pending.GetType(), "AsTask"), pending)!;
        await task.ConfigureAwait(false);
        return new RuntimeTcpClient(AndroidNetwork.Get(task, "Result"));
    }
}

internal sealed class RuntimeTcpClient : IDisposable
{
    private readonly object client;
    internal RuntimeTcpClient(object client) { this.client = client; }
    public bool NoDelay { set => AndroidNetwork.Set(client, "NoDelay", value); }
    public Stream GetStream() => (Stream)AndroidNetwork.Invoke(AndroidNetwork.Method(client.GetType(), "GetStream"), client)!;
    public void Dispose() => ((IDisposable)client).Dispose();
}

internal static class RuntimeDns
{
    private static Type DnsType => AndroidNetwork.Resolve("System.Net.NameResolution", "System.Net.Dns");
    public static string GetHostName() => (string)AndroidNetwork.Invoke(AndroidNetwork.Method(DnsType, "GetHostName"), null)!;
    public static IPAddress[] GetHostAddresses(string host)
        => (IPAddress[])AndroidNetwork.Invoke(AndroidNetwork.Method(DnsType, "GetHostAddresses", typeof(string)), null, host)!;
}
#endif
