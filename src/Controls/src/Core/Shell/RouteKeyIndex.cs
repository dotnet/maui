#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The route keys Shell navigation can match, indexed by their first segment so a
	/// navigation only probes keys that could match the request instead of every
	/// registered route. Keys keep a stable ordinal (their enumeration order), and every
	/// candidate list is returned in that order so first-match and tie-breaking rules see
	/// the same sequence as a full scan.
	/// </summary>
	/// <remarks>
	/// Registered routes and implicit page routes are kept in separate layers: implicit
	/// routes change on every navigation, so they extend the cached registered layer
	/// instead of forcing it to be rebuilt.
	/// </remarks>
	internal sealed class RouteKeyIndex : IEnumerable<string>
	{
		readonly RouteKeyIndex _base;
		readonly int _offset;
		readonly List<string> _keys = new();
		readonly HashSet<string> _set = new(StringComparer.Ordinal);

		// Keys a global route match can only accept when their first segment equals a
		// segment of the request or of the already matched stack.
		readonly Dictionary<string, OrdinalBucket> _matchBuckets = new(StringComparer.Ordinal);

		// Keys that must always be probed: absolute ("//") keys, keys whose first segment
		// is (or may be) a template parameter, and template keys without parsed metadata.
		readonly List<int> _alwaysProbe = new();

		// Keys by first segment for the Shell tree search, split by a leading "/".
		readonly Dictionary<string, OrdinalBucket> _childBuckets = new(StringComparer.Ordinal);
		readonly Dictionary<string, OrdinalBucket> _absoluteChildBuckets = new(StringComparer.Ordinal);

		public RouteKeyIndex(IEnumerable<string> keys) : this(null, keys)
		{
		}

		public RouteKeyIndex(RouteKeyIndex baseIndex, IEnumerable<string> keys)
		{
			_base = baseIndex;
			_offset = baseIndex?.Count ?? 0;

			foreach (var key in keys)
			{
				if (key is null || (_base?.Contains(key) ?? false) || !_set.Add(key))
					continue;

				int ordinal = _offset + _keys.Count;
				_keys.Add(key);

				var path = key.AsSpan();
				string firstSegment = ShellUriHandler.NextRouteSegment(ref path).ToString();

				AddToBucket(key.StartsWith("/", StringComparison.Ordinal) ? _absoluteChildBuckets : _childBuckets, firstSegment, ordinal);

				if (key.StartsWith("//", StringComparison.Ordinal) ||
					firstSegment.Length == 0 ||
					RouteTemplate.ContainsTemplateSyntax(firstSegment) ||
					(RouteTemplate.ContainsTemplateSyntax(key) && !Routing.TryGetRouteTemplate(key, out _)))
				{
					_alwaysProbe.Add(ordinal);
				}
				else
				{
					AddToBucket(_matchBuckets, firstSegment, ordinal);
				}
			}
		}

		public int Count => _offset + _keys.Count;

		public bool IsEmpty => Count == 0;

		public bool Contains(string key) =>
			key is not null && (_set.Contains(key) || (_base?.Contains(key) ?? false));

		public string this[int ordinal] =>
			ordinal < _offset ? _base[ordinal] : _keys[ordinal - _offset];

		/// <summary>
		/// Adds the ordinals of keys whose first segment equals <paramref name="segment"/>
		/// and which <see cref="ShellUriHandler"/> could therefore match as a global route.
		/// </summary>
		public void AddMatchCandidates(string segment, List<int> ordinals)
		{
			_base?.AddMatchCandidates(segment, ordinals);
			if (segment is not null && _matchBuckets.TryGetValue(segment, out var bucket))
				bucket.AddTo(ordinals);
		}

		public void AddAlwaysProbedCandidates(List<int> ordinals)
		{
			_base?.AddAlwaysProbedCandidates(ordinals);
			ordinals.AddRange(_alwaysProbe);
		}

		/// <summary>
		/// Adds the ordinals of keys whose first segment equals <paramref name="route"/>.
		/// Keys starting with "/" are included only when <paramref name="includeAbsolute"/> is set.
		/// </summary>
		/// <remarks><paramref name="ordinals"/> is only allocated when a key matches.</remarks>
		public void AddChildCandidates(string route, bool includeAbsolute, ref List<int> ordinals)
		{
			_base?.AddChildCandidates(route, includeAbsolute, ref ordinals);
			if (route is null)
				return;

			if (_childBuckets.TryGetValue(route, out var bucket))
			{
				ordinals ??= new List<int>();
				bucket.AddTo(ordinals);
			}

			if (includeAbsolute && _absoluteChildBuckets.TryGetValue(route, out bucket))
			{
				ordinals ??= new List<int>();
				bucket.AddTo(ordinals);
			}
		}

		/// <summary>Sorts candidate ordinals into enumeration order and removes duplicates.</summary>
		public static void Normalize(List<int> ordinals)
		{
			if (ordinals.Count < 2)
				return;

			ordinals.Sort();
			int write = 1;
			for (int read = 1; read < ordinals.Count; read++)
			{
				if (ordinals[read] != ordinals[write - 1])
					ordinals[write++] = ordinals[read];
			}

			ordinals.RemoveRange(write, ordinals.Count - write);
		}

		public IEnumerator<string> GetEnumerator()
		{
			if (_base is not null)
			{
				foreach (var key in _base)
					yield return key;
			}

			foreach (var key in _keys)
				yield return key;
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

		static void AddToBucket(Dictionary<string, OrdinalBucket> buckets, string segment, int ordinal)
		{
			if (buckets.TryGetValue(segment, out var bucket))
			{
				bucket.Add(ordinal);
				buckets[segment] = bucket;
			}
			else
			{
				buckets[segment] = new OrdinalBucket(ordinal);
			}
		}

		struct OrdinalBucket
		{
			int _first;
			List<int> _additional;

			public OrdinalBucket(int first) => _first = first;

			public void Add(int ordinal)
			{
				if (_additional is null)
					_additional = new List<int>(1);
				_additional.Add(ordinal);
			}

			public void AddTo(List<int> ordinals)
			{
				ordinals.Add(_first);
				if (_additional is not null)
					ordinals.AddRange(_additional);
			}
		}
	}
}
