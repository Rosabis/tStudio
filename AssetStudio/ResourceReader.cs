using System;
using System.IO;
using System.Xml.Linq;

namespace AssetStudio
{
    public class ResourceReader
    {
        private bool needSearch;
        private string path;
        private SerializedFile assetsFile;
        private long offset;
        private long size;
        private BinaryReader reader;

        public int Size => (int)size;
        public int Offset => (int)offset;
        internal long Start => offset;

        public ResourceReader(string path, SerializedFile assetsFile, long offset, long size)
        {
            needSearch = true;
            this.path = path;
            this.assetsFile = assetsFile;
            this.offset = offset;
            this.size = size;
        }

        public ResourceReader(BinaryReader reader, long offset, long size)
        {
            this.reader = reader;
            this.offset = offset;
            this.size = size;
        }

        private BinaryReader GetReader()
        {
            if (needSearch)
            {
                var resourceFileName = Path.GetFileName(path);
       
                if (assetsFile.assetsManager.resourceFileReaders.TryGetValue(resourceFileName, out reader))
                {
                    needSearch = false;
                    return reader;
                }
                if (AssetsHelper.onDemand)
                {
                    var cache = assetsFile.cache;
                    if (cache != null)
                    {
                        var stream = cache.GetRangeStream(offset, size);
                        reader = new BinaryReader(stream);
                        //assetsFile.assetsManager.resourceFileReaders.TryAdd(resourceFileName, reader);
                        return reader;

                    }
                }
                var assetsFileDirectory = Path.GetDirectoryName(assetsFile.fullName);
                var resourceFilePath = Path.Combine(assetsFileDirectory, resourceFileName);
                if (!File.Exists(resourceFilePath))
                {
                    var findFiles = Directory.GetFiles(assetsFileDirectory, resourceFileName, SearchOption.AllDirectories);
                    if (findFiles.Length > 0)
                    {
                        resourceFilePath = findFiles[0];
                    }
                }
                if (File.Exists(resourceFilePath))
                {
                    needSearch = false;
                    reader = new BinaryReader(File.OpenRead(resourceFilePath));
                    assetsFile.assetsManager.resourceFileReaders.TryAdd(resourceFileName, reader);
                    return reader;
                }
                throw new FileNotFoundException($"Can't find the resource file {resourceFileName}");
            }
            else
            {
                return reader;
            }
        }

        public byte[] GetData()
        {
            var bytes = new byte[checked((int)size)];
            GetData(bytes);
            return bytes;
        }

        public void GetData(byte[] buff)
        {
            if (size < 0 || size > buff.Length) throw new ArgumentOutOfRangeException(nameof(buff));
            var source = GetReader();
            // Only a fresh range stream is already positioned at the requested offset.
            using var range = needSearch ? source : null;
            if (range == null) source.BaseStream.Position = offset;
            int read = 0;
            while (read < size)
            {
                int count = source.Read(buff, read, (int)size - read);
                if (count == 0) throw new EndOfStreamException("Truncated resource data.");
                read += count;
            }
        }

        public void WriteData(string path)
        {
            if (size < 0) throw new ArgumentOutOfRangeException(nameof(size));
            var binaryReader = GetReader();
            using var range = needSearch ? binaryReader : null;
            if (range == null) binaryReader.BaseStream.Position = offset;
            using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                var buffer = new byte[81920];
                long left = size;
                while (left > 0)
                {
                    int read = binaryReader.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (read == 0) throw new EndOfStreamException("Truncated resource data.");
                    writer.Write(buffer, 0, read);
                    left -= read;
                }
            }
        }
    }
}
