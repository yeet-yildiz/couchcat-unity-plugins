using System;
using System.Buffers;
using NUnit.Framework;

namespace CouchCat.Core.Tests
{
    public class SnapshotSourceTests
    {
        /// <summary>A source written the way the README shows.</summary>
        private sealed class Score : ISnapshotSource
        {
            private const byte Version = 1;
            private readonly PooledByteBuffer buffer = new PooledByteBuffer();
            public string Name;
            public int Points;

            public void Capture(IBufferWriter<byte> output)
            {
                buffer.Reset();
                buffer.WriteByte(Version);
                buffer.WriteString(Name);
                buffer.WriteInt(Points);
                output.Write(buffer.Written);
            }

            public void Restore(ReadOnlySpan<byte> data)
            {
                buffer.Load(data);
                byte version = buffer.ReadByte();
                if (version != Version) throw new ByteReadException($"Version {version} isn't supported.");
                string name = buffer.ReadString(32);
                int points = buffer.ReadInt();
                (Name, Points) = (name, points); // only once everything was read
            }
        }

        private sealed class Output : IBufferWriter<byte>
        {
            private readonly byte[] bytes = new byte[256];
            private int count;
            public ReadOnlySpan<byte> Written => bytes.AsSpan(0, count);
            public void Advance(int written) => count += written;
            public Memory<byte> GetMemory(int sizeHint = 0) => bytes.AsMemory(count);
            public Span<byte> GetSpan(int sizeHint = 0) => bytes.AsSpan(count);
        }

        [Test]
        public void ASource_RestoresWhatItCaptured()
        {
            var output = new Output();
            new Score { Name = "Ada", Points = 12 }.Capture(output);
            var restored = new Score { Name = "old", Points = 1 };
            restored.Restore(output.Written);
            Assert.AreEqual(("Ada", 12), (restored.Name, restored.Points));
        }

        [Test]
        public void ASource_KeepsItsState_WhenTheDataIsBad()
        {
            var output = new Output();
            new Score { Name = "Ada", Points = 12 }.Capture(output);
            var data = output.Written.ToArray();
            var score = new Score { Name = "old", Points = 1 };
            for (int length = 0; length < data.Length; length++)
                Assert.Throws<ByteReadException>(() => score.Restore(data.AsSpan(0, length)));
            data[0] = 2;
            Assert.Throws<ByteReadException>(() => score.Restore(data));
            Assert.AreEqual(("old", 1), (score.Name, score.Points));
        }
    }
}
