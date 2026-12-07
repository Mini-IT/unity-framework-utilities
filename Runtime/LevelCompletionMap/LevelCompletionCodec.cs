using System;
using System.Collections;

namespace MiniIT.Utils
{
	public interface ILevelCompletionCodec
	{
		byte[] Encode(BitArray completedLevels);
		BitArray Decode(byte[] data);
	}

	public sealed class LevelCompletionCodec : ILevelCompletionCodec
	{
		private const int CHUNK_VERSION = 1;
		private const int DELTA_VERSION = 2;
		private const int SKIPPED_LEVELS_FLAG = 1;
		private const int MAX_PREFIX_LENGTH = 15;
		private const int MAX_CHUNK_LENGTH = 63;

		private enum ChunkType
		{
			AllIncomplete = 0b00,
			AllComplete = 0b01,
			BitMask = 0b10,
			CompletedOffsets = 0b11,
		}

		/// <summary>
		/// Encodes completion flags in level order, starting with level 1 at index 0.
		/// Trailing incomplete levels are implicit.
		/// </summary>
		public byte[] Encode(BitArray completedLevels)
		{
			if (completedLevels == null)
			{
				throw new ArgumentNullException(nameof(completedLevels));
			}

			int end = completedLevels.Length;
			while (end > 0 && !completedLevels[end - 1])
			{
				end--;
			}
			int prefix = 0;
			while (prefix < MAX_PREFIX_LENGTH && prefix < end && completedLevels[prefix])
			{
				prefix++;
			}

			int remaining = end - prefix;
			if (remaining == 0)
			{
				return new byte[] { (byte)((CHUNK_VERSION << 4) | prefix) };
			}

			long completedSize = 1 + GetVarIntSize(end);
			long skippedSize = completedSize;
			int previousCompleted = 0;
			int previousSkipped = 0;
			for (int level = 1; level < end; level++)
			{
				if (completedLevels[level - 1])
				{
					completedSize += GetVarIntSize(level - previousCompleted);
					previousCompleted = level;
				}
				else
				{
					skippedSize += GetVarIntSize(level - previousSkipped);
					previousSkipped = level;
				}
			}

			int deltaSize = checked((int)Math.Min(completedSize, skippedSize));
			int minimumChunkSize = 2 + (remaining - 1) / MAX_CHUNK_LENGTH;
			if (minimumChunkSize <= deltaSize)
			{
				byte[] chunkData = EncodeChunks(completedLevels, prefix, remaining, deltaSize);
				if (chunkData != null)
				{
					return chunkData;
				}
			}

			bool skipped = skippedSize < completedSize;
			var data = new byte[deltaSize];
			data[0] = (byte)((DELTA_VERSION << 4) | (skipped ? SKIPPED_LEVELS_FLAG : 0));
			int position = 1;
			WriteVarInt(data, ref position, end);
			int previous = 0;
			for (int level = 1; level < end; level++)
			{
				if (completedLevels[level - 1] != skipped)
				{
					WriteVarInt(data, ref position, level - previous);
					previous = level;
				}
			}
			return data;
		}

		private static byte[] EncodeChunks(BitArray completedLevels, int prefix, int remaining, int maxSize)
		{
			var headers = new byte[remaining];
			var costs = new int[remaining + 1];
			for (int start = remaining - 1; start >= 0; start--)
			{
				int completedCount = 0;
				int bestCost = int.MaxValue;
				int limit = Math.Min(MAX_CHUNK_LENGTH, remaining - start);
				for (int length = 1; length <= limit; length++)
				{
					if (completedLevels[prefix + start + length - 1])
					{
						completedCount++;
					}

					ChunkType type;
					int payloadSize = 0;
					if (completedCount == 0)
					{
						type = ChunkType.AllIncomplete;
					}
					else if (completedCount == length)
					{
						type = ChunkType.AllComplete;
					}
					else
					{
						int maskSize = (length + 7) / 8;
						payloadSize = Math.Min(maskSize, 1 + completedCount);
						type = payloadSize == maskSize ? ChunkType.BitMask : ChunkType.CompletedOffsets;
					}

					int cost = 1 + payloadSize + costs[start + length];
					if (cost <= bestCost)
					{
						bestCost = cost;
						headers[start] = (byte)(((int)type << 6) | length);
					}
				}
				costs[start] = bestCost;
			}

			if (costs[0] >= maxSize)
			{
				return null;
			}

			var data = new byte[1 + costs[0]];
			data[0] = (byte)((CHUNK_VERSION << 4) | prefix);
			int position = 1;
			for (int start = 0; start < remaining;)
			{
				byte header = headers[start];
				data[position++] = header;
				int length = header & MAX_CHUNK_LENGTH;
				switch ((ChunkType)(header >> 6))
				{
					case ChunkType.BitMask:
						for (int offset = 0; offset < length; offset++)
						{
							if (completedLevels[prefix + start + offset])
							{
								data[position + offset / 8] |= (byte)(1 << (offset % 8));
							}
						}
						position += (length + 7) / 8;
						break;
					case ChunkType.CompletedOffsets:
						int countPosition = position++;
						for (int offset = 0; offset < length; offset++)
						{
							if (completedLevels[prefix + start + offset])
							{
								data[position++] = (byte)offset;
							}
						}
						data[countPosition] = (byte)(position - countPosition - 1);
						break;
				}
				start += length;
			}
			return data;
		}

		/// <summary>
		/// Decodes the completion flags from either supported format version.
		/// Levels beyond the returned bit array are incomplete.
		/// </summary>
		public BitArray Decode(byte[] data)
		{
			if (data == null)
			{
				throw new ArgumentNullException(nameof(data));
			}
			if (data.Length == 0)
			{
				throw new FormatException("Missing level completion header.");
			}
			switch (data[0] >> 4)
			{
				case CHUNK_VERSION:
					return DecodeChunks(data);
				case DELTA_VERSION:
					return DecodeDeltas(data);
				default:
					throw new NotSupportedException("Unsupported level completion format version.");
			}
		}

		private static BitArray DecodeChunks(byte[] data)
		{
			int prefix = data[0] & MAX_PREFIX_LENGTH;
			var completedLevels = new BitArray(prefix, true);
			int end = prefix;
			int position = 1;
			while (position < data.Length)
			{
				byte header = data[position++];
				int length = header & MAX_CHUNK_LENGTH;
				if (length == 0 || length > int.MaxValue - end)
				{
					throw new FormatException("Invalid level completion chunk length.");
				}
				int start = end;
				end += length;
				if (end > completedLevels.Length)
				{
					completedLevels.Length = (int)Math.Max(end, Math.Min(completedLevels.Length * 2L, int.MaxValue));
				}

				ChunkType type = (ChunkType)(header >> 6);
				switch (type)
				{
					case ChunkType.AllIncomplete:
						break;
					case ChunkType.AllComplete:
						for (int index = start; index < end; index++)
						{
							completedLevels[index] = true;
						}
						break;
					case ChunkType.BitMask:
						int maskSize = (length + 7) / 8;
						if (maskSize > data.Length - position)
						{
							throw new FormatException("Truncated level completion bit mask.");
						}
						for (int offset = 0; offset < length; offset++)
						{
							completedLevels[start + offset] = (data[position + offset / 8] & (1 << (offset % 8))) != 0;
						}
						position += maskSize;
						break;
					case ChunkType.CompletedOffsets:
						if (position == data.Length)
						{
							throw new FormatException("Missing level completion offset count.");
						}
						int count = data[position++];
						if (count > length || count > data.Length - position)
						{
							throw new FormatException("Invalid level completion offset count.");
						}
						int previous = -1;
						for (int index = 0; index < count; index++)
						{
							int offset = data[position++];
							if (offset <= previous || offset >= length)
							{
								throw new FormatException("Invalid level completion offset.");
							}
							completedLevels[start + offset] = true;
							previous = offset;
						}
						break;
				}
			}
			if (prefix == 0 && end > 0 && completedLevels[0])
			{
				throw new FormatException("Invalid level completion prefix.");
			}
			completedLevels.Length = end;
			return completedLevels;
		}

		private static BitArray DecodeDeltas(byte[] data)
		{
			int mode = data[0] & 0x0F;
			if (mode != 0 && mode != SKIPPED_LEVELS_FLAG)
			{
				throw new FormatException("Invalid level completion delta mode.");
			}

			bool skipped = mode == SKIPPED_LEVELS_FLAG;
			int position = 1;
			int end = ReadVarInt(data, ref position);
			var completedLevels = new BitArray(end, skipped);
			int level = 0;
			while (position < data.Length)
			{
				int delta = ReadVarInt(data, ref position);
				if (delta >= end - level)
				{
					throw new FormatException("Level completion delta reaches or exceeds the last completed level.");
				}
				level += delta;
				completedLevels[level - 1] = !skipped;
			}
			completedLevels[end - 1] = true;
			return completedLevels;
		}

		private static int GetVarIntSize(int value)
		{
			int size = 1;
			while (value >= 0x80)
			{
				value >>= 7;
				size++;
			}
			return size;
		}

		private static void WriteVarInt(byte[] data, ref int position, int value)
		{
			while (value >= 0x80)
			{
				data[position++] = (byte)((value & 0x7F) | 0x80);
				value >>= 7;
			}
			data[position++] = (byte)value;
		}

		private static int ReadVarInt(byte[] data, ref int position)
		{
			int value = 0;
			for (int shift = 0; shift <= 28 && position < data.Length; shift += 7)
			{
				byte next = data[position++];
				if (shift == 28 && next > 0x07)
				{
					break;
				}

				value |= (next & 0x7F) << shift;
				if ((next & 0x80) == 0)
				{
					if (next != 0)
					{
						return value;
					}
					break;
				}
			}
			throw new FormatException("Invalid level completion varint.");
		}
	}
}
