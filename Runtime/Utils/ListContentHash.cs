using System;
using System.Collections;
using System.Globalization;

namespace MiniIT.Utils
{
	/// <summary>
	/// A stable 64-bit hash of an ordered list's contents.
	/// </summary>
	public readonly struct ListContentHash : IEquatable<ListContentHash>
	{
		private const ulong OFFSET = 14695981039346656037UL;
		private const ulong PRIME = 1099511628211UL;
		private static readonly ulong s_empty = Append(OFFSET, 0);

		public ulong Value { get; }
		public static ListContentHash Empty => new ListContentHash(s_empty);
		public bool IsEmpty => Value == s_empty;

		public ListContentHash(ulong value)
		{
			Value = value;
		}

		public bool Equals(ListContentHash other) => Value == other.Value;
		public override bool Equals(object obj) => obj is ListContentHash other && Equals(other);
		public override int GetHashCode() => Value.GetHashCode();

		/// <summary>
		/// Hashes an acyclic list, including nested lists and dictionaries in enumeration order.
		/// Returns null for non-list inputs or unsupported element types.
		/// </summary>
		public static ListContentHash? Calculate(object value)
		{
			ulong hash = OFFSET;
			if (value is IList list && AppendList(ref hash, list))
			{
				return new ListContentHash(hash);
			}

			return null;
		}

		private static ulong Append(ulong hash, ulong value) => unchecked((hash ^ value) * PRIME);

		private static bool AppendList(ref ulong hash, IList list)
		{
			hash = Append(hash, (ulong)list.Count);
			foreach (object item in list)
			{
				if (!AppendItem(ref hash, item))
				{
					return false;
				}
			}
			return true;
		}

		private static bool AppendItem(ref ulong hash, object item)
		{
			switch (item)
			{
				case null:
					hash = Append(hash, 0);
					return true;
				case IList list:
					hash = Append(hash, item is byte[] ? 1UL : 2UL);
					return AppendList(ref hash, list);
				case IDictionary map:
					hash = Append(Append(hash, 3), (ulong)map.Count);
					foreach (DictionaryEntry entry in map)
					{
						if (!AppendItem(ref hash, entry.Key) || !AppendItem(ref hash, entry.Value))
						{
							return false;
						}
					}
					return true;
			}

			TypeCode type = Type.GetTypeCode(item.GetType());
			switch (type)
			{
				case TypeCode.String:
					hash = Append(hash, 4);
					return AppendString(ref hash, (string)item);
				case TypeCode.Boolean:
					hash = Append(Append(hash, 5), (bool)item ? 1UL : 0UL);
					return true;
				case TypeCode.Byte:
				case TypeCode.SByte:
				case TypeCode.Char:
				case TypeCode.Int16:
				case TypeCode.UInt16:
				case TypeCode.Int32:
				case TypeCode.UInt32:
				case TypeCode.Int64:
					hash = AppendInteger(hash, Convert.ToInt64(item, CultureInfo.InvariantCulture));
					return true;
				case TypeCode.UInt64:
					ulong integer = Convert.ToUInt64(item, CultureInfo.InvariantCulture);
					hash = Append(Append(hash, 7), integer);
					return true;
				case TypeCode.Single:
				case TypeCode.Double:
					double number = Convert.ToDouble(item, CultureInfo.InvariantCulture);
					long bits = number == 0 ? 0 : double.IsNaN(number) ? 0x7ff8000000000000L : BitConverter.DoubleToInt64Bits(number);
					hash = Append(Append(hash, 8), unchecked((ulong)bits));
					return true;
				case TypeCode.Decimal:
					hash = Append(hash, 9);
					return AppendString(ref hash, ((decimal)item).ToString("G29", CultureInfo.InvariantCulture));
				default:
					return false;
			}
		}

		private static ulong AppendInteger(ulong hash, long value) =>
			Append(Append(hash, value < 0 ? 6UL : 7UL), unchecked((ulong)value));

		private static bool AppendString(ref ulong hash, string value)
		{
			hash = Append(hash, (ulong)value.Length);
			foreach (char character in value)
			{
				hash = Append(hash, character);
			}
			return true;
		}
	}
}
