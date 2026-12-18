using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace AssetStudio
{
    public interface ITypeTreeProvider
    {
        string Name { get; }
        bool IsLoaded { get; }
        int TypeCount { get; }
        bool Load(string filePath);
        TypeTree FindTypeTree(SerializedType serializedType);
    }
}

namespace AssetStudio.Plugin
{
    public interface IFileLoader
    {
        int Priority { get; }
        bool ReturnsBundleFile { get; }
        bool CanProcessFile(Stream file, string filename);
        Stream ProcessFile(Stream file, string filename);
        BundleFile ProcessBundle(FileReader reader);
    }

    public abstract class FileLoader : IFileLoader
    {
        public virtual int Priority => 100;
        public virtual bool ReturnsBundleFile => false;
        public abstract bool CanProcessFile(Stream file, string filename);
        public virtual Stream ProcessFile(Stream file, string filename) => file;
        public virtual BundleFile ProcessBundle(FileReader reader) => throw new NotSupportedException();
    }

    public static class PluginManager
    {
        private static IFileLoader[] loaders = Array.Empty<IFileLoader>();
        public static ITypeTreeProvider Provider { get; private set; }

        // Only load an assembly explicitly chosen by the user, never from an asset scan.
        public static int Load(string path, Func<string, string> selectData)
        {
            var types = Assembly.LoadFrom(Path.GetFullPath(path)).GetExportedTypes()
                .Where(t => !t.IsAbstract && !t.ContainsGenericParameters && t.GetConstructor(Type.EmptyTypes) != null &&
                    (typeof(IFileLoader).IsAssignableFrom(t) || typeof(ITypeTreeProvider).IsAssignableFrom(t)))
                .Select(t => Activator.CreateInstance(t)).ToArray();
            if (types.Length == 0) throw new InvalidDataException("No compatible file loader or type tree provider found.");
            var provider = types.OfType<ITypeTreeProvider>().SingleOrDefault();
            if (provider != null)
            {
                var source = selectData(provider.Name);
                if (source == null) return 0;
                if (!provider.Load(source) || !provider.IsLoaded) throw new InvalidDataException("The provider rejected the selected data file.");
            }
            var added = types.OfType<IFileLoader>().ToArray();
            loaders = added.Concat(loaders).DistinctBy(loader => loader.GetType()).OrderByDescending(loader => loader.Priority).ToArray();
            if (provider != null) Provider = provider;
            return types.Length;
        }

        public static void Clear()
        {
            loaders = Array.Empty<IFileLoader>();
            Provider = null;
        }

        internal static FileReader Open(string path, Game game, out IFileLoader bundleLoader)
        {
            bundleLoader = null;
            var registered = loaders;
            if (registered.Length == 0) return new FileReader(path);
            var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Stream stream = source;
            try
            {
                foreach (var loader in registered)
                {
                    bool accepted = loader.CanProcessFile(source, path);
                    source.Position = 0;
                    if (!accepted) continue;
                    stream = loader.ProcessFile(source, path);
                    if (stream == null || !stream.CanRead || !stream.CanSeek)
                        throw new InvalidDataException("A file loader must return a readable, seekable stream.");
                    stream.Position = 0;
                    if (loader.ReturnsBundleFile) bundleLoader = loader;
                    break;
                }
                return new FileReader(path, stream, game) { PluginSource = ReferenceEquals(source, stream) ? null : source };
            }
            catch
            {
                if (!ReferenceEquals(stream, source)) stream?.Dispose();
                source.Dispose();
                throw;
            }
        }
    }
}
