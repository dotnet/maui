#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using IOPath = System.IO.Path;

namespace Microsoft.Maui.Controls
{
	internal class ShellUriHandler
	{
		static readonly char[] _pathSeparators = { '/', '\\' };
		static readonly char[] _querySeparator = { '?' };
		const string _pathSeparator = "/";

		internal static Uri FormatUri(Uri path, Shell shell)
		{
			if (path.OriginalString.StartsWith("..", StringComparison.Ordinal) && shell?.CurrentState != null)
			{
				string originalString = path.OriginalString;
				int queryIndex = originalString.IndexOf('?', StringComparison.Ordinal);
				string pathPart = queryIndex < 0 ? originalString : originalString.Substring(0, queryIndex);
				string queryString = queryIndex < 0 ? String.Empty : originalString.Substring(queryIndex);

				var pages = ShellNavigationManager.BuildFlattenedNavigationStack(shell);

				List<string> restOfPath = new List<string>();
				bool dotsAllParsed = false;
				foreach (var p in pathPart.Split(_pathSeparators))
				{
					if (p != ".." || dotsAllParsed)
					{
						dotsAllParsed = true;
						restOfPath.Add(p);
						continue;
					}

					var lastPage = pages[pages.Count - 1];
					if (lastPage == null)
						break;

					pages.Remove(lastPage);

					List<string> buildUpPages = new List<string>();

					foreach (var page in pages)
					{
						if (page == null)
							continue;

						var route = Routing.GetResolvedRoute(page) ?? Routing.GetRoute(page);
						buildUpPages.AddRange(CollapsePath(route, buildUpPages, false));
					}

					restOfPath = buildUpPages;
				}

				string[] shellRoutes = new[]
				{
					shell.CurrentItem.Route,
					shell.CurrentItem.CurrentItem.Route,
					shell.CurrentItem.CurrentItem.CurrentItem.Route,
				};

				restOfPath = CollapsePath(restOfPath.ToArray(), shellRoutes, true);
				restOfPath.Insert(0, shell.CurrentItem.CurrentItem.CurrentItem.Route);
				restOfPath.Insert(0, shell.CurrentItem.CurrentItem.Route);
				restOfPath.Insert(0, shell.CurrentItem.Route);

				var result = $"{String.Join(_pathSeparator, restOfPath)}{queryString}";
				var returnValue = ConvertToStandardFormat("scheme", "host", null, new Uri(result, UriKind.Relative));
				return new Uri(FormatUri(returnValue.PathAndQuery), UriKind.Relative);
			}

			if (path.IsAbsoluteUri)
			{
				return new Uri(FormatUri(path.OriginalString), UriKind.Absolute);
			}

			return new Uri(FormatUri(path.OriginalString), UriKind.Relative);
		}

		internal static string FormatUri(string path)
		{
			return path.Replace(_pathSeparators[1], _pathSeparator[0]);
		}

		// When an absolute route is prefixed with ".." segments ("//../../Page2"), Uri
		// normalization inside ConvertToStandardFormat silently discards those segments,
		// so the number of pages each ".." should pop has to be captured up front
		internal static int CountLeadingDotDotSegments(Uri request)
		{
			if (request == null || request.IsAbsoluteUri)
				return 0;

			var path = FormatUri(request.OriginalString);
			if (!path.StartsWith("//", StringComparison.Ordinal))
				return 0;

			int count = 0;
			foreach (var segment in RetrievePaths(StripQuery(path)))
			{
				if (segment != "..")
					break;

				count++;
			}

			return count;
		}

		internal static Uri CreateUri(string path)
		{
			path = FormatUri(path);

			// on iOS if the uri starts with // it'll instantiate as absolute with
			// file: as the default scheme where as android just crashes
			// so this checks if it starts with / and just forces relative
			if (path.StartsWith(_pathSeparator, StringComparison.Ordinal))
				return new Uri(path, UriKind.Relative);

			if (Uri.TryCreate(path, UriKind.Absolute, out Uri result))
				return result;

			return new Uri(path, UriKind.Relative);
		}

		public static bool IsTargetRelativePop(ShellNavigationParameters request)
		{
			if (request?.TargetState?.Location?.OriginalString == null)
				return false;

			bool isRelativePopping = false;

			// If the user is popping with PopAsync or ".."
			// we need to know this so we don't clear the query parameters off
			// the destination location

			// Strip the query string the same way FormatUri does when it resolves "..",
			// so "..?x=1" is classified as a relative pop too
			var dest = StripQuery(request.TargetState.Location.OriginalString);

			foreach (var path in RetrievePaths(dest))
			{
				if (path != "..")
				{
					isRelativePopping = false;
					break;
				}
				else
					isRelativePopping = true;
			}

			return isRelativePopping;
		}

		public static Uri ConvertToStandardFormat(Shell shell, Uri request)
		{
			request = FormatUri(request, shell);
			return ConvertToStandardFormat(shell?.RouteScheme, shell?.RouteHost, shell?.Route, request);
		}

		public static Uri ConvertToStandardFormat(string routeScheme, string routeHost, string route, Uri request)
		{
			string pathAndQuery = request.IsAbsoluteUri
				? $"{request.Host}/{request.PathAndQuery}"
				: request.OriginalString;

			string query = null;
			int queryIndex = pathAndQuery.IndexOf('?', StringComparison.Ordinal);
			if (queryIndex >= 0)
			{
				// Only the text up to a second '?' (if any) is kept as the query
				int queryLength = pathAndQuery.AsSpan(queryIndex + 1).IndexOf('?');
				query = queryLength < 0 ? pathAndQuery.Substring(queryIndex) : pathAndQuery.Substring(queryIndex, queryLength + 1);
			}

			var segments = new List<string>(RetrievePaths(queryIndex < 0 ? pathAndQuery : pathAndQuery.Substring(0, queryIndex)));

			if (segments[0] != routeHost)
				segments.Insert(0, routeHost);

			if (segments[1] != route)
				segments.Insert(1, route);

			var path = String.Join(_pathSeparator, segments.ToArray());
			string uri = $"{routeScheme}://{path}{query}";

			return new Uri(uri);
		}

		static string StripQuery(string uri)
		{
			int queryIndex = uri.IndexOf('?', StringComparison.Ordinal);
			return queryIndex < 0 ? uri : uri.Substring(0, queryIndex);
		}

		static internal string[] RetrievePaths(string uri) => uri.Split(_pathSeparators, StringSplitOptions.RemoveEmptyEntries);

		static internal ShellNavigationRequest.WhatToDoWithTheStack CalculateStackRequest(Uri uri)
		{
			if (uri.IsAbsoluteUri)
				return ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt;
			else if (uri.OriginalString.StartsWith("//", StringComparison.Ordinal) || uri.OriginalString.StartsWith("\\\\", StringComparison.Ordinal))
				return ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt;


			return ShellNavigationRequest.WhatToDoWithTheStack.PushToIt;
		}

		internal static ShellNavigationRequest GetNavigationRequest(Shell shell, Uri uri, bool enableRelativeShellRoutes = false, bool throwNavigationErrorAsException = true, ShellNavigationParameters shellNavigationParameters = null)
		{
			uri = FormatUri(uri, shell);

			// figure out the intent of the Uri
			ShellNavigationRequest.WhatToDoWithTheStack whatDoIDo = CalculateStackRequest(uri);

			Uri request = ConvertToStandardFormat(shell, uri);

			var possibleRouteMatches = GenerateRoutePaths(shell, request, uri, enableRelativeShellRoutes);

			if (possibleRouteMatches.Count == 0)
			{
				if (throwNavigationErrorAsException)
					throw new ArgumentException($"unable to figure out route for: {uri}", nameof(uri));

				return null;
			}
			else if (possibleRouteMatches.Count > 1)
			{
				string[] matches = new string[possibleRouteMatches.Count];
				int i = 0;
				foreach (var match in possibleRouteMatches)
				{
					matches[i] = match.PathFull;
					i++;
				}

				string matchesFound = String.Join(",", matches);

				if (throwNavigationErrorAsException)
					throw new ArgumentException($"Ambiguous routes matched for: {uri} matches found: {matchesFound}", nameof(uri));

				return null;
			}

			var theWinningRoute = possibleRouteMatches[0];

			RequestDefinition definition =
				new RequestDefinition(theWinningRoute, shell);

			var navigationRequest = new ShellNavigationRequest(definition, whatDoIDo, request.Query, request.Fragment);

			return navigationRequest;
		}

		internal static List<RouteRequestBuilder> GenerateRoutePaths(Shell shell, Uri request)
		{
			request = FormatUri(request, shell);
			return GenerateRoutePaths(shell, request, request, false);
		}

		internal static List<RouteRequestBuilder> GenerateRoutePaths(Shell shell, Uri request, Uri originalRequest, bool enableRelativeShellRoutes)
		{
			var routeKeys = Routing.GetRouteKeys();

			request = FormatUri(request, shell);
			originalRequest = FormatUri(originalRequest, shell);

			List<RouteRequestBuilder> possibleRoutePaths = new List<RouteRequestBuilder>();
			if (!request.IsAbsoluteUri)
				request = ConvertToStandardFormat(shell, request);

			string localPath = request.LocalPath;

			bool relativeMatch = false;
			if (!originalRequest.IsAbsoluteUri &&
				!originalRequest.OriginalString.StartsWith("//", StringComparison.Ordinal))
				relativeMatch = true;

			var segments = new List<string>(RetrievePaths(localPath));

			var depthStart = 0;

			if (segments[0] == shell?.Route)
			{
				segments.RemoveAt(0);
				depthStart = 1;
			}
			else
			{
				depthStart = 0;
			}

			if (relativeMatch && shell?.CurrentItem != null)
			{
				var result = ProcessRelativeRoute(shell, routeKeys, segments, enableRelativeShellRoutes, originalRequest);
				if (result.Count > 0)
					return result;
			}

			possibleRoutePaths.Clear();
			SearchPath(shell, null, segments, possibleRoutePaths, depthStart);

			var bestMatches = GetBestMatches(possibleRoutePaths);
			if (bestMatches.Count > 0)
				return bestMatches;

			bestMatches.Clear();
			ExpandOutGlobalRoutes(possibleRoutePaths, routeKeys);

			foreach (var possibleRoutePath in possibleRoutePaths)
			{
				if (possibleRoutePath.IsFullMatch)
					continue;

				var url = possibleRoutePath.PathFull;
				var currentLocation = possibleRoutePath.GetNodeLocation();

				if (currentLocation.Content == null)
					continue;

				var globalRouteMatches =
					SearchForGlobalRoutes(
						possibleRoutePath.RemainingSegments,
						new ShellNavigationState(url, false).FullLocation,
						currentLocation,
						routeKeys);

				if (globalRouteMatches.Count != 1)
					continue;

				var globalRouteMatch = globalRouteMatches[0];
				bool pathParamsForwarded = false;

				while (possibleRoutePath.NextSegment != null)
				{
					var matchIndex = globalRouteMatch.SegmentsMatched.IndexOf(possibleRoutePath.NextSegment);
					if (matchIndex < 0)
						break;

					possibleRoutePath.AddGlobalRoute(
						globalRouteMatch.GlobalRouteMatches[matchIndex],
						globalRouteMatch.SegmentsMatched[matchIndex]);

					// Forward captured path parameters once
					if (!pathParamsForwarded)
					{
						possibleRoutePath.MergePathParameters(globalRouteMatch);
						pathParamsForwarded = true;
					}
				}
			}

			possibleRoutePaths = GetBestMatches(possibleRoutePaths);

			if (possibleRoutePaths.Count == 0)
			{
				var originalString = originalRequest.OriginalString;
				if (routeKeys.Contains(originalString))
				{
					var builder = new RouteRequestBuilder(originalString, originalString, null, new List<string>(1) { originalString });
					return new List<RouteRequestBuilder> { builder };
				}

				if (!relativeMatch)
				{
					foreach (var route in routeKeys)
					{
						var uri = ConvertToStandardFormat(shell, CreateUri(route));
						if (uri.Equals(request))
						{
							var replaced = originalRequest.OriginalString.Replace("//", "", StringComparison.Ordinal);
							throw new Exception($"Global routes currently cannot be the only page on the stack, so absolute routing to global routes is not supported. For now, just navigate to: {replaced}");
						}
					}
				}
			}
			return possibleRoutePaths;
		}

		static List<RouteRequestBuilder> ProcessRelativeRoute(
			Shell shell,
			RouteKeyIndex routeKeys,
			List<string> segments,
			bool enableRelativeShellRoutes,
			Uri originalRequest)
		{
			// retrieve current location
			var currentLocation = NodeLocation.Create(shell);

			while (currentLocation.Shell != null)
			{
				var pureRoutesMatch = new List<RouteRequestBuilder>();
				var pureGlobalRoutesMatch = new List<RouteRequestBuilder>();

				//currently relative routes to shell routes isn't supported as we aren't creating navigation stacks
				if (enableRelativeShellRoutes)
				{
					SearchPath(currentLocation.LowestChild, null, segments, pureRoutesMatch, 0);
					ExpandOutGlobalRoutes(pureRoutesMatch, routeKeys);
					pureRoutesMatch = GetBestMatches(pureRoutesMatch);
					if (pureRoutesMatch.Count > 0)
					{
						return pureRoutesMatch;
					}
				}

				SearchPath(currentLocation.LowestChild, null, segments, pureGlobalRoutesMatch, 0, ignoreGlobalRoutes: false);
				ExpandOutGlobalRoutes(pureGlobalRoutesMatch, routeKeys);

				if (currentLocation.Content != null && pureGlobalRoutesMatch.Count == 0)
				{
					var matches = SearchForGlobalRoutes(segments, shell.CurrentState.FullLocation, currentLocation, routeKeys);
					pureGlobalRoutesMatch.AddRange(matches);
				}

				pureGlobalRoutesMatch = GetBestMatches(pureGlobalRoutesMatch);
				if (pureGlobalRoutesMatch.Count > 0)
				{
					// currently relative routes to shell routes isn't supported as we aren't creating navigation stacks
					// So right now we will just throw an exception so that once this is implemented
					// GotoAsync doesn't start acting inconsistently and all of a sudden starts creating routes

					int shellElementsMatched =
						pureGlobalRoutesMatch[0].SegmentsMatched.Count -
						pureGlobalRoutesMatch[0].GlobalRouteMatches.Count;

					if (!enableRelativeShellRoutes && shellElementsMatched > 0)
					{
						throw new Exception($"Relative routing to shell elements is currently not supported. Try prefixing your uri with ///: ///{originalRequest}");
					}

					return pureGlobalRoutesMatch;
				}

				currentLocation.Pop();
			}

			string searchPath = String.Join(_pathSeparator, segments);

			if (routeKeys.Contains(searchPath))
			{
				return new List<RouteRequestBuilder> { new RouteRequestBuilder(searchPath, searchPath, null, segments) };
			}

			RouteRequestBuilder builder = null;
			foreach (var segment in segments)
			{
				if (routeKeys.Contains(segment))
				{
					if (builder == null)
						builder = new RouteRequestBuilder(segment, segment, null, segments);
					else
						builder.AddGlobalRoute(segment, segment);
				}
			}

			if (builder != null && builder.IsFullMatch)
				return new List<RouteRequestBuilder> { builder };

			return new List<RouteRequestBuilder>();
		}

		static List<RouteRequestBuilder> SearchForGlobalRoutes(
			List<string> segments,
			Uri startingFrom,
			NodeLocation currentLocation,
			RouteKeyIndex routeKeys)
		{
			List<RouteRequestBuilder> pureGlobalRoutesMatch = new List<RouteRequestBuilder>();
			string newPath = String.Join(_pathSeparator, segments);
			var currentSegments = RetrievePaths(startingFrom.OriginalString);
			var newSegments = CollapsePath(newPath, currentSegments, true);
			List<string> fullRouteWithNewSegments = new List<string>(currentSegments);
			fullRouteWithNewSegments.AddRange(newSegments);

			// This is used to calculate if the global route matches
			RouteRequestBuilder routeRequestBuilder = new RouteRequestBuilder(fullRouteWithNewSegments);

			// add shell element routes
			routeRequestBuilder.AddMatch(currentLocation);

			// add routes that are contributed by global routes
			for (var i = 0; i < currentSegments.Length; i++)
			{
				var currentSeg = currentSegments[i];
				if (routeRequestBuilder.FullSegments.Count <= i || currentSeg != routeRequestBuilder.FullSegments[i])
				{
					routeRequestBuilder.AddGlobalRoute(currentSeg, currentSeg);
				}
			}

			var existingGlobalRoutes = routeRequestBuilder.GlobalRouteMatches.ToList();
			ExpandOutGlobalRoutes(new List<RouteRequestBuilder> { routeRequestBuilder }, routeKeys);
			if (routeRequestBuilder.IsFullMatch)
			{
				RouteRequestBuilder requestBuilderWithNewSegments = new RouteRequestBuilder(newSegments);

				var additionalRouteMatches = routeRequestBuilder.GlobalRouteMatches;
				for (int i = existingGlobalRoutes.Count; i < additionalRouteMatches.Count; i++)
					requestBuilderWithNewSegments.AddGlobalRoute(additionalRouteMatches[i], segments[i - existingGlobalRoutes.Count]);

				// Transfer path parameters captured during ExpandOutGlobalRoutes
				// so template routes still deliver values through this code path.
				requestBuilderWithNewSegments.MergePathParameters(routeRequestBuilder);

				pureGlobalRoutesMatch.Add(requestBuilderWithNewSegments);
			}

			return pureGlobalRoutesMatch;
		}

		// The purpose of this method is to give an accurate representation of what a target URI means based
		// on the current location in the Shell. 
		// If a user is registering full route paths Route.Register("path1/path2/path3")
		// and Shell is currently at "path1/path2" this will just return "path3". 
		// This way if the user navigates with GotoAsync("path3") then that navigation will succeed
		// This also removes implicit routes that might be in the middle of a global route and the shell elements
		// "//MyShellSection/ShellContent_IMPL/Page1" 
		internal static List<string> CollapsePath(
				string myRoute,
				IEnumerable<string> currentRouteStack,
				bool userDefinedRoute) =>
			CollapsePath(RetrievePaths(myRoute), currentRouteStack, userDefinedRoute);

		internal static List<string> CollapsePath(
				string[] myRoute,
				IEnumerable<string> currentRouteStack,
				bool removeUserDefinedRoute)
		{
			var localRouteStack = currentRouteStack.ToList();
			for (var i = localRouteStack.Count - 1; i >= 0; i--)
			{
				var route = localRouteStack[i];
				if (Routing.IsImplicit(route) ||
					(Routing.IsDefault(route) && removeUserDefinedRoute))
				{
					localRouteStack.RemoveAt(i);
				}
			}

			var paths = myRoute.ToList();

			// collapse similar leaves
			int walkBackCurrentStackIndex = -1;

			if (paths.Count > 0)
				walkBackCurrentStackIndex = localRouteStack.IndexOf(paths[0]);

			while (paths.Count > 1 && walkBackCurrentStackIndex >= 0)
			{
				if (localRouteStack.Count <= walkBackCurrentStackIndex)
					break;

				if (paths[0] == localRouteStack[walkBackCurrentStackIndex]
				|| RouteTemplate.IsTemplateSegment(paths[0]))
				{
					paths.RemoveAt(0);
				}
				else
				{
					break;
				}

				walkBackCurrentStackIndex++;
			}

			return paths;
		}

		[ThreadStatic]
		static List<int> s_routeKeyCandidates;

		[ThreadStatic]
		static List<List<int>> s_childRouteKeyCandidateBuffers;
		[ThreadStatic]
		static int s_childRouteKeyCandidateBufferDepth;

		static List<int> GetChildRouteKeyCandidates()
		{
			var buffers = s_childRouteKeyCandidateBuffers ??= new List<List<int>>();
			int depth = s_childRouteKeyCandidateBufferDepth++;
			if (depth == buffers.Count)
				buffers.Add(new List<int>());

			var candidates = buffers[depth];
			candidates.Clear();
			return candidates;
		}

		static bool FindAndAddSegmentMatch(RouteRequestBuilder possibleRoutePath, RouteKeyIndex routeKeys)
		{
			if (possibleRoutePath.IsFullMatch)
				return false;

			var remainingSegments = possibleRoutePath.RemainingSegments;
			var candidates = GetSegmentMatchCandidates(possibleRoutePath, remainingSegments, routeKeys);
			List<(NodeLocation Node, RouteRequestBuilder Builder, List<string> Remaining)> leafSearches = null;
			// Two-pass match enforces literal-route precedence over templated
			// routes (the same priority ASP.NET Core / Blazor use). Pass 0
			// considers only purely-literal route keys; pass 1 considers
			// routes that contain "{param}" segments. Without this, a
			// templated registration could win over an exact literal
			// registration depending on HashSet iteration order.
			for (int pass = 0; pass < 2; pass++)
			{
				bool acceptingTemplates = pass == 1;

				// Among matching literal keys the fewest segments wins, so a parent ("home/savings")
				// beats a child registered first; templated keys keep first-match order.
				string bestRouteKey = null;
				string bestMatch = null;
				int bestSegmentCount = int.MaxValue;

				// First search by collapsing global routes if user is registering routes like "route1/route2/route3"
				foreach (var ordinal in candidates)
				{
					var routeKey = routeKeys[ordinal];
					bool isTemplate = Routing.TryGetRouteTemplate(routeKey, out var routeTemplate);
					if (isTemplate != acceptingTemplates)
						continue;

					string collapsedMatch = GetGlobalRouteMatch(routeKey, possibleRoutePath, remainingSegments, routeTemplate,
						false, out var capturedParameters, out int segmentCount);
					if (!String.IsNullOrWhiteSpace(collapsedMatch))
					{
						if (acceptingTemplates)
						{
							possibleRoutePath.AddGlobalRoute(routeKey, collapsedMatch, capturedParameters);
							return true;
						}

						if (segmentCount < bestSegmentCount)
						{
							bestRouteKey = routeKey;
							bestMatch = collapsedMatch;
							bestSegmentCount = segmentCount;
						}

						continue;
					}

					// If the registered route is a combination of shell items and global routes then we might end up here
					// without the previous tree search finding the correct path.
					// This runs even when a collapsed match was already found:
					// resolving the remaining segments through shell NODES wins
					// over treating them as global pushes, and the completed
					// builder then deduplicates against the sibling match from
					// SearchPath. Gating this on "no best match yet" kept two
					// full matches with the same path alive ("Ambiguous routes
					// matched") whenever a global key shared a content's route
					// name and happened to be probed first.
					if ((possibleRoutePath.Shell != null) &&
						(possibleRoutePath.Item == null || possibleRoutePath.Section == null || possibleRoutePath.Content == null))
					{
						if (leafSearches == null)
						{
							leafSearches = new();
							var nextNode = possibleRoutePath.GetNodeLocation().WalkToNextNode();
							while (nextNode != null)
							{
								// Don't search a branch outside the already matched Shell nodes.
								if ((possibleRoutePath.Item == null || nextNode.Item == possibleRoutePath.Item) &&
									(possibleRoutePath.Section == null || nextNode.Section == possibleRoutePath.Section) &&
									(possibleRoutePath.Content == null || nextNode.Content == possibleRoutePath.Content))
								{
									var leafSearch = new RouteRequestBuilder(possibleRoutePath);
									if (leafSearch.AddMatch(nextNode))
										leafSearches.Add((nextNode, leafSearch, leafSearch.RemainingSegments));
								}

								nextNode = nextNode.WalkToNextNode();
							}
						}

						foreach (var leafSearch in leafSearches)
						{
							string segmentMatch = GetGlobalRouteMatch(routeKey, leafSearch.Builder, leafSearch.Remaining, routeTemplate,
								true, out var leafCaptured, out _);
							if (!String.IsNullOrWhiteSpace(segmentMatch))
							{
								possibleRoutePath.AddMatch(leafSearch.Node);
								possibleRoutePath.AddGlobalRoute(routeKey, segmentMatch, leafCaptured);
								return true;
							}
						}
					}
				}

				if (bestRouteKey != null)
				{
					possibleRoutePath.AddGlobalRoute(bestRouteKey, bestMatch);
					return true;
				}
			}

			// check for exact matches
			if (routeKeys.Contains(possibleRoutePath.NextSegment))
			{
				possibleRoutePath.AddGlobalRoute(possibleRoutePath.NextSegment, possibleRoutePath.NextSegment);
				return true;
			}

			return false;
		}

		// Only keys whose first segment is already matched or still remaining can produce a
		// match below (directly or through a leaf search, whose matched and remaining segments
		// come from the same two lists). The candidates keep the keys' enumeration order, so
		// first-match and tie-breaking behave exactly as when every key is scanned.
		static List<int> GetSegmentMatchCandidates(RouteRequestBuilder possibleRoutePath, List<string> remainingSegments, RouteKeyIndex routeKeys)
		{
			var candidates = s_routeKeyCandidates ??= new List<int>();
			candidates.Clear();

			routeKeys.AddAlwaysProbedCandidates(candidates);

			var matched = possibleRoutePath.SegmentsMatched;
			for (int i = 0; i < matched.Count; i++)
				routeKeys.AddMatchCandidates(matched[i], candidates);

			if (remainingSegments != null)
			{
				for (int i = 0; i < remainingSegments.Count; i++)
					routeKeys.AddMatchCandidates(remainingSegments[i], candidates);
			}

			RouteKeyIndex.Normalize(candidates);
			return candidates;
		}

		internal static ReadOnlySpan<char> NextRouteSegment(ref ReadOnlySpan<char> path)
		{
			int start = 0;
			while (start < path.Length && (path[start] == '/' || path[start] == '\\'))
				start++;
			int end = start;
			while (end < path.Length && path[end] != '/' && path[end] != '\\')
				end++;
			var segment = path.Slice(start, end - start);
			while (end < path.Length && (path[end] == '/' || path[end] == '\\'))
				end++;
			path = path.Slice(end);
			return segment;
		}

		static string GetGlobalRouteMatch(string routeKey, RouteRequestBuilder builder, List<string> remainingSegments,
			RouteTemplate template, bool leaf, out Dictionary<string, string> captures, out int segmentCount)
		{
			captures = null;
			segmentCount = 0;
			if (remainingSegments == null)
				return String.Empty;

			if (template == null && RouteTemplate.ContainsTemplateSyntax(routeKey))
			{
				// Normalized backslash registrations can lack parsed metadata. Preserve the
				// legacy template fallback, including its allocations, for this uncommon path.
				var collapsedRoutes = CollapsePath(routeKey, builder.SegmentsMatched, true);
				var collapsedRoute = String.Join(_pathSeparator, collapsedRoutes);
				if (routeKey.StartsWith("//", StringComparison.Ordinal) &&
					(leaf || RetrievePaths(routeKey)[0] == collapsedRoutes[0]))
					collapsedRoute = "//" + collapsedRoute;
				string match = builder.GetNextSegmentMatch(collapsedRoute);
				segmentCount = RetrievePaths(match).Length;
				return match;
			}

			var path = routeKey.AsSpan();
			int start = 0;
			while (start < path.Length && (path[start] == '/' || path[start] == '\\'))
				start++;
			var collapsedPath = path.Slice(start);
			var segment = NextRouteSegment(ref path);
			var firstSegment = segment;
			int templateOffset = 0;
			var matched = builder.SegmentsMatched;
			int stackIndex = 0;
			for (; stackIndex < matched.Count; stackIndex++)
			{
				if (Routing.IsUserDefined(matched[stackIndex]) && segment.SequenceEqual(matched[stackIndex].AsSpan()))
					break;
			}

			// Keep the last registered segment, even when the entire prefix is already on the stack.
			while (!path.IsEmpty && stackIndex < matched.Count)
			{
				if (!Routing.IsUserDefined(matched[stackIndex]))
				{
					stackIndex++;
					continue;
				}
				if (!segment.SequenceEqual(matched[stackIndex].AsSpan()) &&
					!(template != null && template.Segments[templateOffset].IsParameter))
					break;
				collapsedPath = path;
				segment = NextRouteSegment(ref path);
				templateOffset++;
				stackIndex++;
			}

			bool absolute = routeKey.StartsWith("//", StringComparison.Ordinal) &&
				(leaf || firstSegment.SequenceEqual(segment));
			if (absolute)
			{
				if (matched.Count > 0 && !segment.SequenceEqual(matched[0].AsSpan()))
					return String.Empty;
				// Absolute registrations also validate the already matched URI prefix.
				var collapsed = "//" + String.Join(_pathSeparator, CollapsePath(routeKey, matched, true));
				captures = template == null ? null : new Dictionary<string, string>(StringComparer.Ordinal);
				string match = builder.GetNextSegmentMatch(collapsed, captures, template);
				segmentCount = RetrievePaths(match).Length;
				return match;
			}

			path = collapsedPath;
			int templateIndex = templateOffset;
			while (!path.IsEmpty)
			{
				segment = NextRouteSegment(ref path);
				string next = segmentCount < remainingSegments.Count ? remainingSegments[segmentCount] : null;
				var parameter = template != null ? template.Segments[templateIndex++] : default;
				if (!parameter.IsParameter)
				{
					if (next == null || !segment.SequenceEqual(next.AsSpan()))
						return String.Empty;
					segmentCount++;
				}
				else if (parameter.IsCatchAll)
				{
					if (!String.IsNullOrEmpty(parameter.Constraint))
					{
						string value = String.Join(_pathSeparator, remainingSegments.Skip(segmentCount).Select(Uri.UnescapeDataString));
						if (!RouteTemplate.SatisfiesConstraint(parameter.Constraint, value))
							return String.Empty;
					}
					segmentCount = remainingSegments.Count;
					break;
				}
				else if (next != null)
				{
					var decoded = Uri.UnescapeDataString(next);
					var value = decoded.AsSpan();
					if (parameter.IsMixed)
					{
						if (value.Length <= parameter.Prefix.Length + parameter.Suffix.Length ||
							!value.StartsWith(parameter.Prefix.AsSpan(), StringComparison.Ordinal) ||
							!value.EndsWith(parameter.Suffix.AsSpan(), StringComparison.Ordinal))
							return String.Empty;
						value = value.Slice(parameter.Prefix.Length, value.Length - parameter.Prefix.Length - parameter.Suffix.Length);
					}
					if (!String.IsNullOrEmpty(parameter.Constraint) &&
						!RouteTemplate.SatisfiesConstraint(parameter.Constraint, parameter.IsMixed ? value.ToString() : decoded))
						return String.Empty;
					segmentCount++;
				}
				else if (!parameter.IsOptional)
				{
					return String.Empty;
				}
			}

			if (segmentCount == 0)
				return String.Empty;
			if (template == null)
				return String.Join(_pathSeparator, remainingSegments.GetRange(0, segmentCount));

			// Materialize template captures only after the literal/parameter comparison succeeds.
			captures = new Dictionary<string, string>(StringComparer.Ordinal);
			return builder.GetNextSegmentMatch(collapsedPath.ToString(), captures, template);
		}

		internal static void ExpandOutGlobalRoutes(List<RouteRequestBuilder> possibleRoutePaths, RouteKeyIndex routeKeys)
		{
			foreach (var possibleRoutePath in possibleRoutePaths)
			{
				while (FindAndAddSegmentMatch(possibleRoutePath, routeKeys))
					;

				while (!possibleRoutePath.IsFullMatch)
				{
					NodeLocation nodeLocation = new NodeLocation();
					nodeLocation.SetNode(possibleRoutePath.LowestChild);
					List<RouteRequestBuilder> pureGlobalRoutesMatch = new List<RouteRequestBuilder>();
					while (nodeLocation.Shell != null && pureGlobalRoutesMatch.Count == 0)
					{
						SearchPath(nodeLocation.LowestChild, null, possibleRoutePath.RemainingSegments, pureGlobalRoutesMatch, 0, ignoreGlobalRoutes: false);
						nodeLocation.Pop();
					}

					// nothing found or too many things found
					if (pureGlobalRoutesMatch.Count != 1 || pureGlobalRoutesMatch[0].GlobalRouteMatches.Count == 0)
					{
						break;
					}

					for (var i = 0; i < pureGlobalRoutesMatch[0].GlobalRouteMatches.Count; i++)
					{
						var match = pureGlobalRoutesMatch[0];
						// Forward any path parameters captured during the
						// secondary search so templated routes still deliver
						// their values to ApplyQueryAttributes. Only forward
						// once (on the first iteration); subsequent
						possibleRoutePath.AddGlobalRoute(
							match.GlobalRouteMatches[i],
							match.SegmentsMatched[i]);
					}

					// Merge path parameters from the secondary search
					possibleRoutePath.MergePathParameters(pureGlobalRoutesMatch[0]);
				}
			}
		}

		internal static List<RouteRequestBuilder> GetBestMatches(List<RouteRequestBuilder> possibleRoutePaths)
		{
			List<RouteRequestBuilder> bestMatches = new List<RouteRequestBuilder>();
			bool hasRepeatedBuilder = false;
			foreach (var match in possibleRoutePaths)
			{
				if (match.IsFullMatch)
				{
					bool matchFound = false;
					bool alreadyAdded = false;

					// remove duplicates
					foreach (var bestMatch in bestMatches)
					{
						if (ReferenceEquals(bestMatch, match))
							alreadyAdded = true;

						if (bestMatch.Item == match.Item &&
							bestMatch.Section == match.Section &&
							bestMatch.Content == match.Content &&
							bestMatch.GlobalRouteMatches.Count == match.GlobalRouteMatches.Count)
						{
							bool allMatch = true;
							for (var i = 0; i < bestMatch.GlobalRouteMatches.Count; i++)
							{
								if (bestMatch.GlobalRouteMatches[i] != match.GlobalRouteMatches[i])
								{
									allMatch = false;
									break;
								}
							}

							matchFound = allMatch;
						}
					}

					if (!matchFound)
					{
						hasRepeatedBuilder |= alreadyAdded;
						bestMatches.Add(match);
					}
				}
			}

			if (bestMatches.Count > 1 && !hasRepeatedBuilder)
			{
				bool equalSpecificity = true;
				int matchedParts = bestMatches[0].MatchedParts;
				for (int i = 1; i < bestMatches.Count; i++)
				{
					if (bestMatches[i].MatchedParts != matchedParts)
					{
						equalSpecificity = false;
						break;
					}
				}

				if (equalSpecificity)
				{
					// Every pair ties; keep the reverse order produced by the pairwise pass.
					bestMatches.Reverse();
					return bestMatches;
				}
			}

			while (bestMatches.Count > 1)
			{
				List<RouteRequestBuilder> betterMatches = new List<RouteRequestBuilder>();
				for (int i = bestMatches.Count - 1; i >= 0; i--)
				{
					for (int j = i - 1; j >= 0; j--)
					{
						RouteRequestBuilder betterMatch = null;

						if (bestMatches[j].MatchedParts > bestMatches[i].MatchedParts)
							betterMatch = bestMatches[j];
						else if (bestMatches[j].MatchedParts < bestMatches[i].MatchedParts)
							betterMatch = bestMatches[i];

						// nobody wins
						if (betterMatch == null)
						{
							if (!betterMatches.Contains(bestMatches[i]))
								betterMatches.Add(bestMatches[i]);

							if (!betterMatches.Contains(bestMatches[j]))
								betterMatches.Add(bestMatches[j]);
						}
						else if (betterMatch != null && !betterMatches.Contains(betterMatch))
							betterMatches.Add(betterMatch);
					}
				}

				// Nothing was trimmed on last pass
				if (bestMatches.Count == betterMatches.Count)
					return betterMatches;

				bestMatches = betterMatches;
			}

			return bestMatches;
		}

		internal class NodeLocation
		{
			public Shell Shell { get; private set; }
			public ShellItem Item { get; private set; }
			public ShellSection Section { get; private set; }
			public ShellContent Content { get; private set; }
			public object LowestChild =>
				(object)Content ?? (object)Section ?? (object)Item ?? (object)Shell;


			public static NodeLocation Create(Shell shell)
			{
				NodeLocation location = new NodeLocation();
				location.SetNode(
					(object)shell.CurrentItem?.CurrentItem?.CurrentItem ??
					(object)shell.CurrentItem?.CurrentItem ??
					(object)shell.CurrentItem ??
					(object)shell);

				return location;
			}

			public void SetNode(object node)
			{
				switch (node)
				{
					case Shell shell:
						Shell = shell;
						Item = null;
						Section = null;
						Content = null;
						break;
					case ShellItem item:
						Item = item;
						Section = null;
						Content = null;
						if (Shell == null)
							Shell = (Shell)Item.Parent;
						break;
					case ShellSection section:
						Section = section;

						if (Item == null)
							Item = Section.Parent as ShellItem;

						if (Shell == null)
							Shell = (Shell)Item.Parent;

						Content = null;

						break;
					case ShellContent content:
						Content = content;
						if (Section == null)
							Section = Content.Parent as ShellSection;

						if (Item == null)
							Item = Section.Parent as ShellItem;

						if (Shell == null)
							Shell = (Shell)Item.Parent;

						break;

				}
			}

			public Uri GetUri()
			{
				List<string> paths = new List<string>();
				paths.Add(Shell.RouteHost);
				paths.Add(Shell.Route);
				if (Item != null && !Routing.IsImplicit(Item))
					paths.Add(Item.Route);
				if (Section != null && !Routing.IsImplicit(Section))
					paths.Add(Section.Route);
				if (Content != null && !Routing.IsImplicit(Content))
					paths.Add(Content.Route);

				string uri = String.Join(_pathSeparator, paths);
				return new Uri($"{Shell.RouteScheme}://{uri}");
			}

			public void Pop()
			{
				if (Content != null)
					Content = null;
				else if (Section != null)
					Section = null;
				else if (Item != null)
					Item = null;
				else if (Shell != null)
					Shell = null;
			}

			public NodeLocation WalkToNextNode()
			{
				int itemIndex = 0;
				int sectionIndex = 0;
				int contentIndex = 0;

				if (Item != null)
				{
					itemIndex = Shell.Items.IndexOf(Item);
				}

				if (Section != null)
				{
					sectionIndex = Item.Items.IndexOf(Section);
				}

				if (Content != null)
				{
					contentIndex = Section.Items.IndexOf(Content) + 1;
				}

				for (int i = itemIndex; i < Shell.Items.Count; i++)
				{
					for (int j = sectionIndex; j < Shell.Items[i].Items.Count; j++)
					{
						for (int k = contentIndex; k < Shell.Items[i].Items[j].Items.Count;)
						{
							var nodeLocation = new NodeLocation();
							nodeLocation.SetNode(Shell.Items[i]);
							nodeLocation.SetNode(Shell.Items[i].Items[j]);
							nodeLocation.SetNode(Shell.Items[i].Items[j].Items[k]);
							return nodeLocation;
						}

						contentIndex = 0;
					}

					sectionIndex = 0;
				}

				return null;
			}
		}

		static void SearchPath(
			object node,
			RouteRequestBuilder currentMatchedPath,
			List<string> segments,
			List<RouteRequestBuilder> possibleRoutePaths,
			int depthToStart,
			int myDepth = -1,
			NodeLocation currentLocation = null,
			bool ignoreGlobalRoutes = true)
		{
			if (node is GlobalRouteItem && ignoreGlobalRoutes)
				return;

			++myDepth;
			currentLocation = currentLocation ?? new NodeLocation();
			currentLocation.SetNode(node);

			IEnumerable items = null;
			if (depthToStart > myDepth)
			{
				items = GetItems(node, ignoreGlobalRoutes);
				if (items == null)
					return;

				foreach (var nextNode in items)
				{
					SearchPath(nextNode, null, segments, possibleRoutePaths, depthToStart, myDepth, currentLocation, ignoreGlobalRoutes);
				}
				return;
			}

			string shellSegment = GetRoute(node);
			string userSegment = null;

			if (currentMatchedPath == null)
			{
				userSegment = segments[0];
			}
			else
			{
				userSegment = currentMatchedPath.NextSegment;
			}

			if (userSegment == null)
				return;

			RouteRequestBuilder builder = null;
			if (shellSegment == userSegment || Routing.IsImplicit(shellSegment))
			{
				if (currentMatchedPath == null)
					builder = new RouteRequestBuilder(shellSegment, userSegment, node, segments);
				else
				{
					builder = new RouteRequestBuilder(currentMatchedPath);
					builder.AddMatch(shellSegment, userSegment, node);
				}

				if (!Routing.IsImplicit(shellSegment) || shellSegment == userSegment)
					possibleRoutePaths.Add(builder);
			}

			items = GetItems(node, ignoreGlobalRoutes);
			if (items == null)
				return;

			foreach (var nextNode in items)
			{
				SearchPath(nextNode, builder, segments, possibleRoutePaths, depthToStart, myDepth, currentLocation, ignoreGlobalRoutes);
			}
		}

		static string GetRoute(object node)
		{
			switch (node)
			{
				case Shell shell:
					return shell.Route;
				case ShellItem item:
					return item.Route;
				case ShellSection section:
					return section.Route;
				case ShellContent content:
					return content.Route;
				case GlobalRouteItem routeItem:
					return routeItem.Route;

			}

			throw new ArgumentException($"{node}", nameof(node));
		}

		static IEnumerable GetItems(object node, bool ignoreGlobalRoutes)
		{
			IEnumerable results = null;
			switch (node)
			{
				case IShellController shell:
					results = shell.GetItems();
					break;
				case IShellItemController item:
					results = item.GetItems();
					break;
				case IShellSectionController section:
					results = section.GetItems();
					break;
				case ShellContent content:
					results = Array.Empty<object>();
					break;
				case GlobalRouteItem routeItem:
					results = routeItem.Items;
					break;
			}

			if (results == null)
				throw new ArgumentException($"{node}", nameof(node));

			foreach (var result in results)
				yield return result;

			if (ignoreGlobalRoutes || node is GlobalRouteItem)
				yield break;

			var keys = Routing.GetRouteKeys();
			var candidates = GetChildRouteKeyCandidates();
			try
			{
				keys.AddChildCandidates(GetRoute(node) ?? string.Empty, node is Shell, ref candidates);
				if (candidates.Count == 0)
					yield break;

				RouteKeyIndex.Normalize(candidates);

				foreach (var ordinal in candidates)
				{
					var key = keys[ordinal];
					yield return new GlobalRouteItem(key, key);
				}
			}
			finally
			{
				s_childRouteKeyCandidateBufferDepth--;
			}
		}


		internal class GlobalRouteItem
		{
			readonly string _path;
			public GlobalRouteItem(string path, string sourceRoute)
			{
				_path = path;
				SourceRoute = sourceRoute;
			}

			public IEnumerable Items
			{
				get
				{
					var segments = RetrievePaths(_path).ToList().Skip(1).ToList();

					if (segments.Count == 0)
						return Array.Empty<object>();

					var route = Routing.FormatRoute(segments);

					return new[] { new GlobalRouteItem(route, SourceRoute) };
				}
			}

			public string Route
			{
				get
				{
					var segments = RetrievePaths(_path);

					if (segments.Length == 0)
						return string.Empty;

					return segments[0];
				}
			}

			public bool IsFinished
			{
				get
				{
					var segments = RetrievePaths(_path).ToList().Skip(1).ToList();

					if (segments.Count == 0)
						return true;

					return false;
				}
			}

			public string SourceRoute { get; }
		}
	}
}
