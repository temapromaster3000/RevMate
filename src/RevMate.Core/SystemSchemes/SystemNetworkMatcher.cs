using System;
using System.Collections.Generic;
using System.Globalization;

namespace RevMate.Core.SystemSchemes
{
    /// <summary>
    /// Геометрия продолжений систем и сборка групп. Не зависит от Revit API.
    /// </summary>
    public static class SystemNetworkMatcher
    {
        private const string PipeKind = "Трубопровод";
        private const double GeometryTolerance = 1e-6;
        private const double DirectionAngleToleranceRadians = 1e-4;
        private const double NegativeGapToleranceMm = 1.0;
        private const double SizeToleranceRatio = 0.05;
        private const double MinSizeToleranceMm = 1.0;

        public static bool TryMatchEnds(
            SystemContinuationEnd first,
            SystemContinuationEnd second,
            SystemNetworkSearchOptions options,
            out double gapMm,
            out double offsetMm)
        {
            gapMm = 0.0;
            offsetMm = 0.0;

            if (first == null || second == null || options == null)
            {
                return false;
            }

            if (first.SystemId == second.SystemId)
            {
                return false;
            }

            if (!string.Equals(first.SystemKey, second.SystemKey, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(first.Domain, second.Domain, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(first.Shape, second.Shape, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!AreSizesCompatible(first.Size1, first.Size2, second.Size1, second.Size2))
            {
                return false;
            }

            double ax = first.DirectionX;
            double ay = first.DirectionY;
            double az = first.DirectionZ;
            double bx = second.DirectionX;
            double by = second.DirectionY;
            double bz = second.DirectionZ;

            double lengthA = Math.Sqrt(ax * ax + ay * ay + az * az);
            double lengthB = Math.Sqrt(bx * bx + by * by + bz * bz);
            if (lengthA < GeometryTolerance || lengthB < GeometryTolerance)
            {
                return false;
            }

            ax /= lengthA;
            ay /= lengthA;
            az /= lengthA;
            bx /= lengthB;
            by /= lengthB;
            bz /= lengthB;

            double dot = ax * bx + ay * by + az * bz;
            if (dot > 1.0)
            {
                dot = 1.0;
            }
            else if (dot < -1.0)
            {
                dot = -1.0;
            }

            double angle = Math.Acos(dot);
            double maxAngleRadians = options.MaxAngleDegrees * Math.PI / 180.0;
            if (angle < Math.PI - maxAngleRadians - DirectionAngleToleranceRadians)
            {
                return false;
            }

            double ex = ax - bx;
            double ey = ay - by;
            double ez = az - bz;
            double axisLength = Math.Sqrt(ex * ex + ey * ey + ez * ez);
            if (axisLength < GeometryTolerance)
            {
                return false;
            }

            ex /= axisLength;
            ey /= axisLength;
            ez /= axisLength;

            double dx = second.X - first.X;
            double dy = second.Y - first.Y;
            double dz = second.Z - first.Z;

            double axial = dx * ex + dy * ey + dz * ez;
            if (axial < -NegativeGapToleranceMm || axial > options.MaxGapMm + GeometryTolerance)
            {
                return false;
            }

            double lateralX = dx - axial * ex;
            double lateralY = dy - axial * ey;
            double lateralZ = dz - axial * ez;
            double offset = Math.Sqrt(
                lateralX * lateralX +
                lateralY * lateralY +
                lateralZ * lateralZ);

            if (offset > options.MaxOffsetMm + GeometryTolerance)
            {
                return false;
            }

            gapMm = axial < 0.0 ? 0.0 : axial;
            offsetMm = offset;
            return true;
        }

        public static bool AreSizesCompatible(
            double firstSize1,
            double firstSize2,
            double secondSize1,
            double secondSize2)
        {
            return IsSizeCompatible(firstSize1, secondSize1) &&
                   IsSizeCompatible(firstSize2, secondSize2);
        }

        public static List<SystemContinuationMatch> FindGapLinks(
            IReadOnlyList<SystemContinuationEnd> ends,
            SystemNetworkSearchOptions options)
        {
            List<SystemContinuationMatch> links = new List<SystemContinuationMatch>();
            if (ends == null || ends.Count < 2 || options == null ||
                !IsValidOptions(options))
            {
                return links;
            }

            Dictionary<string, List<SystemContinuationEnd>> buckets =
                new Dictionary<string, List<SystemContinuationEnd>>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemContinuationEnd end in ends)
            {
                if (end == null || end.SystemId <= 0)
                {
                    continue;
                }

                string key = (end.SystemKey ?? string.Empty) + "\n" +
                             (end.Domain ?? string.Empty) + "\n" +
                             (end.Shape ?? string.Empty);
                List<SystemContinuationEnd> bucket;
                if (!buckets.TryGetValue(key, out bucket))
                {
                    bucket = new List<SystemContinuationEnd>();
                    buckets.Add(key, bucket);
                }

                bucket.Add(end);
            }

            double maxDistance = Math.Sqrt(
                options.MaxGapMm * options.MaxGapMm +
                options.MaxOffsetMm * options.MaxOffsetMm) + 1.0;

            foreach (List<SystemContinuationEnd> bucket in buckets.Values)
            {
                for (int i = 0; i < bucket.Count; i++)
                {
                    SystemContinuationEnd first = bucket[i];
                    for (int j = i + 1; j < bucket.Count; j++)
                    {
                        SystemContinuationEnd second = bucket[j];
                        if (first.SystemId == second.SystemId)
                        {
                            continue;
                        }

                        if (Math.Abs(first.X - second.X) > maxDistance ||
                            Math.Abs(first.Y - second.Y) > maxDistance ||
                            Math.Abs(first.Z - second.Z) > maxDistance)
                        {
                            continue;
                        }

                        double gap;
                        double offset;
                        if (!TryMatchEnds(first, second, options, out gap, out offset))
                        {
                            continue;
                        }

                        links.Add(new SystemContinuationMatch
                        {
                            FirstSystemId = first.SystemId,
                            SecondSystemId = second.SystemId,
                            IsConnected = false,
                            GapMm = gap,
                            OffsetMm = offset
                        });
                    }
                }
            }

            return links;
        }

        public static List<SystemNetworkSuggestion> BuildGroups(
            IReadOnlyList<SystemNetworkSystem> systems,
            IReadOnlyList<SystemContinuationMatch> links)
        {
            List<SystemNetworkSuggestion> result = new List<SystemNetworkSuggestion>();
            foreach (SystemNetworkSuggestion chain in BuildChains(systems, links))
            {
                if (chain.SystemIds.Count >= 2)
                {
                    result.Add(chain);
                }
            }

            SortSuggestions(result);
            return result;
        }

        public static List<SystemNetworkSuggestion> BuildChains(
            IReadOnlyList<SystemNetworkSystem> systems,
            IReadOnlyList<SystemContinuationMatch> links)
        {
            return BuildChainsFromNodes(NormalizeSystems(systems), links);
        }

        public static List<SystemNetworkSuggestion> BuildNetworks(
            IReadOnlyList<SystemNetworkSystem> systems,
            IReadOnlyList<SystemContinuationMatch> links,
            IReadOnlyList<SystemContinuationEnd> openEnds,
            SystemNetworkSearchOptions options)
        {
            List<SystemNetworkSystem> nodes = NormalizeSystems(systems);
            List<SystemNetworkSuggestion> chains = BuildChainsFromNodes(nodes, links);
            if (options == null || !options.IncludeTwoPipe || chains.Count < 2)
            {
                return FilterChains(chains);
            }

            Dictionary<long, SystemNetworkSystem> nodeById =
                new Dictionary<long, SystemNetworkSystem>();
            foreach (SystemNetworkSystem node in nodes)
            {
                nodeById[node.Id] = node;
            }

            Dictionary<long, int> chainBySystem = new Dictionary<long, int>();
            for (int i = 0; i < chains.Count; i++)
            {
                foreach (long systemId in chains[i].SystemIds)
                {
                    chainBySystem[systemId] = i;
                }
            }

            bool[] eligible = new bool[chains.Count];
            HashSet<long>[] chainEquipment = new HashSet<long>[chains.Count];
            for (int i = 0; i < chains.Count; i++)
            {
                HashSet<long> equipment = new HashSet<long>();
                string kind = null;
                bool uniformKind = true;
                foreach (long systemId in chains[i].SystemIds)
                {
                    SystemNetworkSystem node;
                    if (!nodeById.TryGetValue(systemId, out node) ||
                        string.IsNullOrEmpty(node.Kind))
                    {
                        uniformKind = false;
                        break;
                    }

                    if (kind == null)
                    {
                        kind = node.Kind;
                    }
                    else if (!string.Equals(kind, node.Kind, StringComparison.OrdinalIgnoreCase))
                    {
                        uniformKind = false;
                        break;
                    }

                    if (node.ConnectedEquipmentIds != null)
                    {
                        foreach (long equipmentId in node.ConnectedEquipmentIds)
                        {
                            if (equipmentId > 0)
                            {
                                equipment.Add(equipmentId);
                            }
                        }
                    }
                }

                chainEquipment[i] = equipment;
                eligible[i] = uniformKind &&
                              string.Equals(kind, PipeKind, StringComparison.OrdinalIgnoreCase);
            }

            Dictionary<string, TwoPipeCandidate> candidates =
                new Dictionary<string, TwoPipeCandidate>(StringComparer.Ordinal);

            Dictionary<long, List<int>> chainsByEquipment = new Dictionary<long, List<int>>();
            for (int i = 0; i < chains.Count; i++)
            {
                if (!eligible[i])
                {
                    continue;
                }

                foreach (long equipmentId in chainEquipment[i])
                {
                    List<int> indices;
                    if (!chainsByEquipment.TryGetValue(equipmentId, out indices))
                    {
                        indices = new List<int>();
                        chainsByEquipment.Add(equipmentId, indices);
                    }

                    indices.Add(i);
                }
            }

            foreach (List<int> indices in chainsByEquipment.Values)
            {
                for (int i = 0; i < indices.Count; i++)
                {
                    for (int j = i + 1; j < indices.Count; j++)
                    {
                        int first = indices[i];
                        int second = indices[j];
                        if (first == second)
                        {
                            continue;
                        }

                        TwoPipeCandidate candidate =
                            GetOrCreateTwoPipeCandidate(candidates, first, second);
                        candidate.SharedEquipmentCount++;
                    }
                }
            }

            double maxDistance = IsFiniteNonNegative(options.MaxTwoPipeDistanceMm)
                ? options.MaxTwoPipeDistanceMm
                : 0.0;
            if (openEnds != null && maxDistance > 0.0)
            {
                List<SystemContinuationEnd> relevantEnds = new List<SystemContinuationEnd>();
                foreach (SystemContinuationEnd end in openEnds)
                {
                    if (end == null || end.SystemId <= 0)
                    {
                        continue;
                    }

                    int chainIndex;
                    if (chainBySystem.TryGetValue(end.SystemId, out chainIndex) &&
                        eligible[chainIndex])
                    {
                        relevantEnds.Add(end);
                    }
                }

                for (int i = 0; i < relevantEnds.Count; i++)
                {
                    SystemContinuationEnd firstEnd = relevantEnds[i];
                    int firstChain = chainBySystem[firstEnd.SystemId];
                    for (int j = i + 1; j < relevantEnds.Count; j++)
                    {
                        SystemContinuationEnd secondEnd = relevantEnds[j];
                        int secondChain = chainBySystem[secondEnd.SystemId];
                        if (firstChain == secondChain)
                        {
                            continue;
                        }

                        double dx = firstEnd.X - secondEnd.X;
                        double dy = firstEnd.Y - secondEnd.Y;
                        double dz = firstEnd.Z - secondEnd.Z;
                        double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (distance > maxDistance + GeometryTolerance)
                        {
                            continue;
                        }

                        TwoPipeCandidate candidate =
                            GetOrCreateTwoPipeCandidate(candidates, firstChain, secondChain);
                        if (distance < candidate.MinEndpointDistance)
                        {
                            candidate.MinEndpointDistance = distance;
                        }
                    }
                }
            }

            List<TwoPipeCandidate> orderedCandidates =
                new List<TwoPipeCandidate>(candidates.Values);
            orderedCandidates.Sort((left, right) =>
            {
                int byEquipment = right.SharedEquipmentCount.CompareTo(left.SharedEquipmentCount);
                if (byEquipment != 0)
                {
                    return byEquipment;
                }

                int byDistance = left.MinEndpointDistance.CompareTo(right.MinEndpointDistance);
                if (byDistance != 0)
                {
                    return byDistance;
                }

                int byFirst = left.FirstChain.CompareTo(right.FirstChain);
                return byFirst != 0 ? byFirst : left.SecondChain.CompareTo(right.SecondChain);
            });

            bool[] used = new bool[chains.Count];
            List<SystemNetworkSuggestion> result = new List<SystemNetworkSuggestion>();
            foreach (TwoPipeCandidate candidate in orderedCandidates)
            {
                if (used[candidate.FirstChain] || used[candidate.SecondChain])
                {
                    continue;
                }

                used[candidate.FirstChain] = true;
                used[candidate.SecondChain] = true;
                result.Add(MergeChains(
                    chains[candidate.FirstChain],
                    chains[candidate.SecondChain],
                    nodes));
            }

            for (int i = 0; i < chains.Count; i++)
            {
                if (!used[i] && chains[i].SystemIds.Count >= 2)
                {
                    result.Add(chains[i]);
                }
            }

            SortSuggestions(result);
            return result;
        }

        private static List<SystemNetworkSystem> NormalizeSystems(
            IReadOnlyList<SystemNetworkSystem> systems)
        {
            List<SystemNetworkSystem> nodes = new List<SystemNetworkSystem>();
            if (systems == null)
            {
                return nodes;
            }

            HashSet<long> seen = new HashSet<long>();
            foreach (SystemNetworkSystem system in systems)
            {
                if (system == null || system.Id <= 0 || !seen.Add(system.Id))
                {
                    continue;
                }

                nodes.Add(system);
            }

            return nodes;
        }

        private static List<SystemNetworkSuggestion> BuildChainsFromNodes(
            List<SystemNetworkSystem> nodes,
            IReadOnlyList<SystemContinuationMatch> links)
        {
            List<SystemNetworkSuggestion> result = new List<SystemNetworkSuggestion>();
            if (nodes == null || nodes.Count == 0)
            {
                return result;
            }

            Dictionary<long, long> parent = new Dictionary<long, long>();
            foreach (SystemNetworkSystem node in nodes)
            {
                parent[node.Id] = node.Id;
            }

            List<SystemContinuationMatch> validLinks = new List<SystemContinuationMatch>();
            if (links != null)
            {
                foreach (SystemContinuationMatch link in links)
                {
                    if (link == null || link.FirstSystemId == link.SecondSystemId)
                    {
                        continue;
                    }

                    if (!parent.ContainsKey(link.FirstSystemId) ||
                        !parent.ContainsKey(link.SecondSystemId))
                    {
                        continue;
                    }

                    validLinks.Add(link);
                    Union(parent, link.FirstSystemId, link.SecondSystemId);
                }
            }

            Dictionary<long, List<SystemContinuationMatch>> linksByRoot =
                new Dictionary<long, List<SystemContinuationMatch>>();
            foreach (SystemContinuationMatch link in validLinks)
            {
                long root = Find(parent, link.FirstSystemId);
                List<SystemContinuationMatch> groupLinks;
                if (!linksByRoot.TryGetValue(root, out groupLinks))
                {
                    groupLinks = new List<SystemContinuationMatch>();
                    linksByRoot.Add(root, groupLinks);
                }

                groupLinks.Add(link);
            }

            List<long> rootOrder = new List<long>();
            Dictionary<long, List<SystemNetworkSystem>> nodesByRoot =
                new Dictionary<long, List<SystemNetworkSystem>>();
            foreach (SystemNetworkSystem node in nodes)
            {
                long root = Find(parent, node.Id);
                List<SystemNetworkSystem> groupNodes;
                if (!nodesByRoot.TryGetValue(root, out groupNodes))
                {
                    groupNodes = new List<SystemNetworkSystem>();
                    nodesByRoot.Add(root, groupNodes);
                    rootOrder.Add(root);
                }

                groupNodes.Add(node);
            }

            foreach (long root in rootOrder)
            {
                List<SystemNetworkSystem> groupNodes = nodesByRoot[root];
                SystemNetworkSuggestion suggestion = new SystemNetworkSuggestion();
                foreach (SystemNetworkSystem node in groupNodes)
                {
                    suggestion.SystemIds.Add(node.Id);
                    suggestion.SystemNames.Add(node.Name ?? string.Empty);
                }

                List<SystemContinuationMatch> groupLinks;
                if (linksByRoot.TryGetValue(root, out groupLinks))
                {
                    foreach (SystemContinuationMatch link in groupLinks)
                    {
                        if (link.IsConnected)
                        {
                            suggestion.ConnectedLinkCount++;
                        }
                        else
                        {
                            suggestion.GapLinkCount++;
                            suggestion.MaxGapMm = Math.Max(suggestion.MaxGapMm, link.GapMm);
                            suggestion.MaxOffsetMm = Math.Max(suggestion.MaxOffsetMm, link.OffsetMm);
                        }
                    }
                }

                result.Add(suggestion);
            }

            return result;
        }

        private static List<SystemNetworkSuggestion> FilterChains(
            List<SystemNetworkSuggestion> chains)
        {
            List<SystemNetworkSuggestion> result = new List<SystemNetworkSuggestion>();
            if (chains != null)
            {
                foreach (SystemNetworkSuggestion chain in chains)
                {
                    if (chain.SystemIds.Count >= 2)
                    {
                        result.Add(chain);
                    }
                }
            }

            SortSuggestions(result);
            return result;
        }

        private static SystemNetworkSuggestion MergeChains(
            SystemNetworkSuggestion first,
            SystemNetworkSuggestion second,
            List<SystemNetworkSystem> nodes)
        {
            HashSet<long> ids = new HashSet<long>(first.SystemIds);
            ids.UnionWith(second.SystemIds);

            SystemNetworkSuggestion merged = new SystemNetworkSuggestion
            {
                IsTwoPipe = true,
                GapLinkCount = first.GapLinkCount + second.GapLinkCount,
                ConnectedLinkCount = first.ConnectedLinkCount + second.ConnectedLinkCount,
                MaxGapMm = Math.Max(first.MaxGapMm, second.MaxGapMm),
                MaxOffsetMm = Math.Max(first.MaxOffsetMm, second.MaxOffsetMm)
            };

            foreach (SystemNetworkSystem node in nodes)
            {
                if (ids.Contains(node.Id))
                {
                    merged.SystemIds.Add(node.Id);
                    merged.SystemNames.Add(node.Name ?? string.Empty);
                }
            }

            return merged;
        }

        private static TwoPipeCandidate GetOrCreateTwoPipeCandidate(
            Dictionary<string, TwoPipeCandidate> candidates,
            int firstChain,
            int secondChain)
        {
            if (firstChain > secondChain)
            {
                int temp = firstChain;
                firstChain = secondChain;
                secondChain = temp;
            }

            string key = firstChain.ToString(CultureInfo.InvariantCulture) + ":" +
                         secondChain.ToString(CultureInfo.InvariantCulture);
            TwoPipeCandidate candidate;
            if (!candidates.TryGetValue(key, out candidate))
            {
                candidate = new TwoPipeCandidate
                {
                    FirstChain = firstChain,
                    SecondChain = secondChain
                };
                candidates.Add(key, candidate);
            }

            return candidate;
        }

        private static void SortSuggestions(List<SystemNetworkSuggestion> suggestions)
        {
            suggestions.Sort((left, right) =>
            {
                int byCount = right.SystemIds.Count.CompareTo(left.SystemIds.Count);
                if (byCount != 0)
                {
                    return byCount;
                }

                string leftName = left.SystemNames.Count > 0 ? left.SystemNames[0] : string.Empty;
                string rightName = right.SystemNames.Count > 0 ? right.SystemNames[0] : string.Empty;
                return string.Compare(leftName, rightName, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        private static bool IsSizeCompatible(double first, double second)
        {
            double max = Math.Max(Math.Abs(first), Math.Abs(second));
            double tolerance = Math.Max(MinSizeToleranceMm, max * SizeToleranceRatio);
            return Math.Abs(first - second) <= tolerance + GeometryTolerance;
        }

        private static bool IsValidOptions(SystemNetworkSearchOptions options)
        {
            return IsFiniteNonNegative(options.MaxGapMm) &&
                   IsFiniteNonNegative(options.MaxOffsetMm) &&
                   IsFiniteNonNegative(options.MaxAngleDegrees) &&
                   options.MaxAngleDegrees < 90.0;
        }

        private sealed class TwoPipeCandidate
        {
            public int FirstChain { get; set; }

            public int SecondChain { get; set; }

            public int SharedEquipmentCount { get; set; }

            public double MinEndpointDistance { get; set; } = double.PositiveInfinity;
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private static long Find(Dictionary<long, long> parent, long id)
        {
            long root = id;
            while (parent[root] != root)
            {
                root = parent[root];
            }

            while (parent[id] != id)
            {
                long next = parent[id];
                parent[id] = root;
                id = next;
            }

            return root;
        }

        private static void Union(Dictionary<long, long> parent, long firstId, long secondId)
        {
            long firstRoot = Find(parent, firstId);
            long secondRoot = Find(parent, secondId);
            if (firstRoot != secondRoot)
            {
                parent[secondRoot] = firstRoot;
            }
        }
    }
}
