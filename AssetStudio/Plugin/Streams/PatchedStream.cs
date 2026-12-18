using System;
using System.IO;

namespace AssetStudio.Plugin.Streams
{
    public class PatchedStream : ReadOnlyBaseStream
    {
        private readonly System.Collections.Generic.List<(int Offset, byte[] Contents)> _patches;

        public PatchedStream(Stream baseStream, System.Collections.Generic.IEnumerable<(int Offset, byte[] Contents)> patches)
            : base(baseStream)
        {
            _patches = new System.Collections.Generic.List<(int Offset, byte[] Contents)>(patches);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, _stream.Length - _stream.Position);
            if (count == 0)
                return 0;

            var remaining = count;
            var read = 0;
            while (remaining != 0)
            {
                var startPosition = _stream.Position;
                var endPosition = startPosition + remaining;

                (int Offset, byte[] Contents) applicablePatch = default;
                bool hasApplicable = false;
                foreach (var patch in _patches)
                {
                    if (startPosition >= patch.Offset)
                    {
                        applicablePatch = patch;
                        hasApplicable = true;
                    }
                }
                if (hasApplicable)
                {
                    var patchOffset = (int)(startPosition - applicablePatch.Offset);
                    var patchCount = Math.Min(remaining, applicablePatch.Contents.Length - patchOffset);

                    read += patchCount;
                    remaining -= patchCount;
                    _stream.Position += patchCount;

                    applicablePatch.Contents.AsSpan(patchOffset, patchCount).CopyTo(buffer.Slice(read - patchCount, patchCount));
                    continue;
                }

                (int Offset, byte[] Contents) nextPatch = default;
                bool hasNext = false;
                foreach (var patch in _patches)
                {
                    if (patch.Offset > startPosition && endPosition > patch.Offset && (!hasNext || patch.Offset < nextPatch.Offset))
                    {
                        nextPatch = patch;
                        hasNext = true;
                    }
                }
                if (hasNext)
                {
                    var streamReadAmount = (int)(nextPatch.Offset - startPosition);
                    _stream.CheckedRead(buffer.Slice(read, streamReadAmount));
                    read += streamReadAmount;
                    remaining -= streamReadAmount;
                    continue;
                }

                _stream.CheckedRead(buffer.Slice(read, remaining));
                read += remaining;
                remaining = 0;
            }

            return read;
        }
    }
}
