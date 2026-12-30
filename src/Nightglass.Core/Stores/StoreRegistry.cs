using System.Reflection;
using System.Runtime.Loader;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

/// <summary>The built-in providers plus any plugin assemblies.</summary>
public sealed class StoreRegistry
{
    public IReadOnlyList<IStoreProvider> Providers { get; }
    StoreRegistry(IReadOnlyList<IStoreProvider> providers) => Providers = providers;

    public static IReadOnlyList<IStoreProvider> BuiltIn() =>
        [new SteamStore(), new EpicStore(), new GogStore(), new XboxStore(), new UbisoftStore(), new EaStore(),
         new BattleNetStore(), new AmazonStore(), new ItchStore(), new RockstarStore()];

    /// <param name="pluginFolder">
    /// Must be writable by administrators only, because plugins run with the launcher's rights.
    /// Layout: plugins/{Name}/{Name}.dll with public IStoreProvider types.
    /// </param>
    public static StoreRegistry Load(string? pluginFolder, Action<string> log)
    {
        var all = BuiltIn().ToList();
        if (pluginFolder is not null && Directory.Exists(pluginFolder))
            foreach (var dir in Directory.EnumerateDirectories(pluginFolder))
            {
                var dll = Path.Combine(dir, Path.GetFileName(dir) + ".dll");
                if (!File.Exists(dll)) continue;
                try
                {
                    var types = new PluginContext(dll).LoadFromAssemblyPath(dll).GetExportedTypes()
                        .Where(t => !t.IsAbstract && typeof(IStoreProvider).IsAssignableFrom(t));
                    foreach (var type in types)
                    {
                        var provider = (IStoreProvider)Activator.CreateInstance(type)!;
                        all.RemoveAll(p => p.Id == provider.Id); // a plugin may replace a built-in store
                        all.Add(provider);
                        log($"Loaded store plugin {provider.DisplayName}");
                    }
                }
                catch (Exception e) { log($"Plugin {dll} failed to load: {e.Message}"); }
            }
        return new(all);
    }

    sealed class PluginContext(string path) : AssemblyLoadContext
    {
        readonly AssemblyDependencyResolver _resolver = new(path);
        protected override Assembly? Load(AssemblyName name) =>
            // Share the contracts assembly, otherwise the interface types would not match.
            name.Name == typeof(IStoreProvider).Assembly.GetName().Name ? null
            : _resolver.ResolveAssemblyToPath(name) is { } p ? LoadFromAssemblyPath(p) : null;
    }
}
