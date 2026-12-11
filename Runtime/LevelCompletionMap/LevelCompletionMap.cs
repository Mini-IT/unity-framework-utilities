using System;
using System.Collections;

namespace MiniIT.Utils
{
	public class LevelCompletionMap
	{
		private readonly ILevelCompletionCodec _codec;
		private BitArray _completedLevels = new BitArray(0);

		public LevelCompletionMap(ILevelCompletionCodec codec)
		{
			_codec = codec ?? throw new ArgumentNullException(nameof(codec));
		}

		public bool IsCompleted(int levelNumber)
		{
			return levelNumber > 0 && levelNumber <= _completedLevels.Length && _completedLevels[levelNumber - 1];
		}

		/// <summary>
		/// Marks a level as completed if it's not completed yet.
		/// </summary>
		/// <param name="levelNumber">number of the level to mark</param>
		/// <returns><c>false</c> if the level was already completed, <c>true</c> if it was the first completion</returns>
		public bool TryComplete(int levelNumber)
		{
			if (IsCompleted(levelNumber))
			{
				return false;
			}

			SetCompleted(levelNumber, true);
			return true;
		}

		public void SetCompleted(int levelNumber, bool completed = true)
		{
			if (levelNumber <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(levelNumber));
			}

			if (levelNumber > _completedLevels.Length)
			{
				if (!completed)
				{
					return;
				}

				_completedLevels.Length = (int)Math.Max(levelNumber, Math.Min(_completedLevels.Length * 2L, int.MaxValue));
			}
			_completedLevels[levelNumber - 1] = completed;
		}

		public byte[] Encode()
		{
			return _codec.Encode(_completedLevels);
		}

		public void Decode(byte[] data)
		{
			_completedLevels = _codec.Decode(data);
		}
	}
}
