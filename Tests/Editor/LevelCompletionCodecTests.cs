using System;
using System.Collections;
using MiniIT.Utils;
using NUnit.Framework;

namespace MiniIT.Framework.Utilities.Tests
{
	public class LevelCompletionCodecTests
	{
		private readonly ILevelCompletionCodec _codec = new LevelCompletionCodec();

		[Test]
		public void EncodesPrefixBoundaries()
		{
			Assert.That(_codec.Encode(new BitArray(900)), Is.EqualTo(new byte[] { 0x10 }));
			Assert.That(_codec.Decode(new byte[] { 0x10 }), Is.Empty);
			for (int length = 1; length <= 15; length++)
			{
				Assert.That(_codec.Encode(Completed(length)), Is.EqualTo(new byte[] { (byte)(0x10 | length) }));
			}
			Assert.That(_codec.Encode(Completed(16)), Is.EqualTo(new byte[] { 0x1F, 0x41 }));
			Assert.That(_codec.Encode(Completed(78)), Is.EqualTo(new byte[] { 0x1F, 0x7F }));
			Assert.That(_codec.Encode(Completed(79)), Is.EqualTo(new byte[] { 0x21, 0x4F }));
			Assert.That(_codec.Decode(new byte[] { 0x1F }), Is.EqualTo(Completed(15)));
			Assert.That(_codec.Decode(new byte[] { 0x1F, 0x41 }), Is.EqualTo(Completed(16)));
			Assert.That(_codec.Decode(new byte[] { 0x1F, 0x7F, 0x41 }), Is.EqualTo(Completed(79)));
		}

		[Test]
		public void DecodesRunExamplesAndAnImplicitTail()
		{
			var data = new byte[] { 0x11, 0x02, 0x42 };
			Assert.That(_codec.Decode(data), Is.EqualTo(new[] { true, false, false, true, true }));
			Assert.That(_codec.Decode(new byte[] { 0x10, 0x01, 0x41 }), Is.EqualTo(new[] { false, true }));

			var levels = Completed(10);
			levels.Length = 1_000_000;
			Assert.That(_codec.Decode(_codec.Encode(levels)), Is.EqualTo(Completed(10)));
		}

		[Test]
		public void RoundTripsMapWhenFirstCompletedLevelIsNotLevelOne()
		{
			var map = new LevelCompletionMap(_codec);
			map.SetCompleted(42);

			var restored = new LevelCompletionMap(_codec);
			restored.Decode(map.Encode());

			Assert.That(restored.IsCompleted(1), Is.False);
			Assert.That(restored.IsCompleted(42), Is.True);
			Assert.That(restored.IsCompleted(43), Is.False);
		}

		[Test]
		public void MapUsesSuppliedCodec()
		{
			var map = new LevelCompletionMap(new TestCodec());
			map.Decode(new byte[] { 42 });
			Assert.That(map.IsCompleted(1), Is.True);
			Assert.That(map.IsCompleted(2), Is.False);

			map.SetCompleted(1, false);
			map.SetCompleted(2);
			Assert.That(map.Encode(), Is.EqualTo(new byte[] { 43 }));
		}

		[Test]
		public void EncodesAndDecodesBitMaskAndOffsets()
		{
			var maskLevels = new[] { true, false, true, false, true, false, true };
			var mask = new byte[] { 0x11, 0x86, 0x2A };
			Assert.That(_codec.Encode(new BitArray(maskLevels)), Is.EqualTo(mask));
			Assert.That(_codec.Decode(mask), Is.EqualTo(maskLevels));

			var sparseLevels = new bool[900];
			Array.Fill(sparseLevels, true, 0, 15);
			sparseLevels[25] = sparseLevels[45] = sparseLevels[65] = true;
			var offsets = new byte[] { 0x1F, 0xF3, 0x03, 0x0A, 0x1E, 0x32 };
			Assert.That(_codec.Encode(new BitArray(sparseLevels)), Is.EqualTo(offsets));
			Assert.That(_codec.Decode(offsets), Is.EqualTo(new ArraySegment<bool>(sparseLevels, 0, 66)));
		}

		[Test]
		public void EncodesAndDecodesCompletedDeltas()
		{
			var levels = new BitArray(1000);
			levels[999] = true;
			Assert.That(_codec.Encode(levels), Is.EqualTo(new byte[] { 0x20, 0xE8, 0x07 }));

			levels[128] = levels[299] = true;
			var deltas = new byte[] { 0x20, 0xE8, 0x07, 0x81, 0x01, 0xAB, 0x01 };
			Assert.That(_codec.Encode(levels), Is.EqualTo(deltas));
			Assert.That(_codec.Decode(deltas), Is.EqualTo(levels));
		}

		[Test]
		public void EncodesAndDecodesSkippedDeltas()
		{
			var levels = Completed(1000);
			levels[16] = levels[47] = false;
			var deltas = new byte[] { 0x21, 0xE8, 0x07, 0x11, 0x1F };
			Assert.That(_codec.Encode(levels), Is.EqualTo(deltas));
			Assert.That(_codec.Decode(deltas), Is.EqualTo(levels));
		}

		[Test]
		public void RoundTripsArbitraryCompletionPatterns()
		{
			var random = new Random(2805);
			for (int sample = 0; sample < 300; sample++)
			{
				var levels = new bool[random.Next(1, 1500)];
				double density = random.NextDouble();
				for (int index = 0; index < levels.Length; index++)
				{
					levels[index] = random.NextDouble() < density;
				}
				int length = Array.FindLastIndex(levels, completed => completed) + 1;
				Assert.That(_codec.Decode(_codec.Encode(new BitArray(levels))), Is.EqualTo(new ArraySegment<bool>(levels, 0, length)));
			}
		}

		[Test]
		public void RejectsUnsupportedAndInvalidData()
		{
			Assert.Throws<NotSupportedException>(() => _codec.Decode(new byte[] { 0x30 }));
			Assert.Throws<FormatException>(() => _codec.Decode(Array.Empty<byte>()));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x10, 0x41 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x11, 0x00 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x11, 0x89, 0x10 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x11, 0xC4, 0x03, 0x01 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x11, 0xC4, 0x01, 0x04 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x11, 0xC4, 0x02, 0x01, 0x01 }));
		}

		[Test]
		public void RejectsInvalidDeltaData()
		{
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x22, 0x01 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x20 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x21, 0x00 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x21, 0x81, 0x00 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x21, 0x80, 0x80, 0x80, 0x80, 0x08 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x20, 0x02, 0x80 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x20, 0x02, 0x00 }));
			Assert.Throws<FormatException>(() => _codec.Decode(new byte[] { 0x21, 0x05, 0x02, 0x03 }));
		}

		[TestCase(1500, 1130, 10, 110, 16)]
		[TestCase(1500, 100, 4, 5, 3)]
		[TestCase(1000, 100, 4, 5, 3)]
		[TestCase(1000, 500, 20, 25, 3)]
		[TestCase(1000, 500, 30, 25, 5)]
		public void TestDataConsistency(int dataLength, int lastCompletedLevel, int holesCount, int holesStartIndex, int holesLength)
		{
			bool[] data = new bool[dataLength];
			Array.Fill(data, true, 0, lastCompletedLevel);

			const ulong PRIME = 1099511628211UL;
			const ulong OFFSET = 14695981039346656037UL;
			ulong rnd = PRIME + OFFSET;

			for (int i = 0; i < holesCount; i++)
			{
				int index = holesStartIndex + (ushort)(rnd += OFFSET) % (lastCompletedLevel - holesStartIndex - holesLength);
				int len = 1 + (ushort)(rnd += OFFSET) % (holesLength - 1);
				Array.Fill(data, false, index, len);
			}

			byte[] encoded = _codec.Encode(new BitArray(data));
			BitArray decoded = _codec.Decode(encoded);

			UnityEngine.Debug.Log("Input Data Length:" + data.Length + " Encoded Length: " + encoded.Length + " Encoded Data:\n" + BitConverter.ToString(encoded).Replace("-", "").ToLower() + "\n" + Convert.ToBase64String(encoded));

			Assert.That(decoded, Is.EqualTo(new ArraySegment<bool>(data, 0, lastCompletedLevel)));
		}

		private static BitArray Completed(int length)
		{
			return new BitArray(length, true);
		}

		private sealed class TestCodec : ILevelCompletionCodec
		{
			public byte[] Encode(BitArray completedLevels)
			{
				Assert.That(completedLevels, Is.EqualTo(new[] { false, true }));
				return new byte[] { 43 };
			}

			public BitArray Decode(byte[] data)
			{
				Assert.That(data, Is.EqualTo(new byte[] { 42 }));
				return Completed(1);
			}
		}
	}
}
