using System.Collections.Generic;

namespace OneJourney.Core
{
    /// <summary>地图节点（配置表 §9）：一层内的一个可选位置。</summary>
    public class RegionMapNode
    {
        public string Id;
        public int EncounterSeed;
        public int Layer;              // 起点之后从 1 计数
        public NodeType Type;
        public string DisplayName;
        public string[] EnemyPoolIds;  // 战斗/精英/首领节点的敌人池（可空）
        public string[] EventPoolIds;  // 事件节点的事件池（可空）
        public readonly List<int> NextIndexes = new List<int>(); // 连接的下一层节点索引

        public static string NodeTypeName(NodeType type)
        {
            switch (type)
            {
                case NodeType.Combat: return "战斗";
                case NodeType.Event: return "事件";
                case NodeType.Camp: return "营地";
                case NodeType.Elite: return "精英";
                case NodeType.Boss: return "首领";
                default: return type.ToString();
            }
        }
    }

    /// <summary>
    /// 区域节点地图（A2-17，配置表 §9）。
    /// 同列贯通，相邻列随机分支，末层汇合至首领。旧档继续沿用存档中的地图。
    /// </summary>
    public static class RegionMap
    {
        public static int LayerCount { get; private set; }

        public static IReadOnlyList<RegionMapNode> Nodes => _nodes;
        public static bool IsGenerated { get; private set; }
        public static ContentRegion Region { get; private set; } = ContentRegion.None;

        /// <summary>当前位置索引；-1 表示起点（尚未进入任何节点）。</summary>
        public static int CurrentNodeIndex { get; private set; } = -1;

        public static IReadOnlyList<int> VisitedIndexes => _visited;
        public static IReadOnlyList<int> Path => _path;

        public static bool IsVisited(int nodeIndex)
        {
            return _visited.Contains(nodeIndex);
        }

        /// <summary>当前层：起点为 0，进入节点后为节点所在层。</summary>
        public static int CurrentLayer => CurrentNodeIndex < 0 ? 0 : _nodes[CurrentNodeIndex].Layer;

        /// <summary>剩余层数（含当前层向后的完整层数）。</summary>
        public static int RemainingLayers => LayerCount - CurrentLayer;

        private static readonly List<RegionMapNode> _nodes = new List<RegionMapNode>();
        private static readonly List<int> _visited = new List<int>();
        private static readonly List<int> _path = new List<int>();

        /// <summary>生成指定区域的地图（草原/密林，配置表 §9）。失败时返回 false 并记录原因。</summary>
        public static bool Generate(ContentRegion region, GameRandom rng)
        {
            Clear();

            if (region != ContentRegion.Plains && region != ContentRegion.Jungle)
            {
                RunRecord.Log(RecordCategory.General, "地图生成失败：未知区域（" + region + "）");
                return false;
            }

            Region = region;
            var layers = JourneyRules.Current.MapLayers;
            bool jungle = region == ContentRegion.Jungle;

            // 区域池（配置表 §9）：草原 EN01/02/04 与 E01-E10；密林 EN06/07/09 与 E11-E20
            string[] combatPool = jungle ? new[] { "EN06", "EN07", "EN09" } : new[] { "EN01", "EN02", "EN04" };
            string[] elitePool = jungle ? new[] { "EN08" } : new[] { "EN03" };
            string[] bossPool = jungle ? new[] { "EN10" } : new[] { "EN05" };
            string[] eventPool = jungle ? JungleEventPool() : PlainsEventPool();

            if (layers == null || layers.Length < 2 || layers[0]?.Nodes == null || rng == null)
                return InvalidLayout();

            int width = layers[0].Nodes.Length;
            int elites = 0;
            for (int row = 0; row < layers.Length; row++)
            {
                var types = layers[row]?.Nodes;
                bool last = row == layers.Length - 1;
                if (types == null || types.Length != (last ? 1 : width)) return InvalidLayout();

                var nodes = new List<RegionMapNode>();
                foreach (string name in types)
                {
                    if (!System.Enum.TryParse(name, out NodeType type) || type.ToString() != name
                        || !System.Enum.IsDefined(typeof(NodeType), type) || (type == NodeType.Boss) != last)
                        return InvalidLayout();

                    if (type == NodeType.Elite) elites++;
                    nodes.Add(new RegionMapNode
                    {
                        Layer = row + 1,
                        Type = type,
                        DisplayName = RegionMapNode.NodeTypeName(type),
                        EnemyPoolIds = type == NodeType.Combat ? combatPool : type == NodeType.Elite ? elitePool
                            : type == NodeType.Boss ? bossPool : null,
                        EventPoolIds = type == NodeType.Event ? eventPool : null
                    });
                }

                rng.Shuffle(nodes);
                foreach (var node in nodes)
                {
                    node.Id = "M" + (_nodes.Count + 1);
                    _nodes.Add(node);
                }
            }

            // 精英少于列数，至少有一条贯通起点与首领的直线不经过精英。
            if (elites >= width) return InvalidLayout();
            LayerCount = layers.Length;
            for (int row = 0; row < LayerCount - 1; row++)
                ConnectLayers(row * width, width, row == LayerCount - 2, rng);

            AssignEncounterSeeds(rng);
            IsGenerated = true;
            return true;
        }

        /// <summary>
        /// 尝试移动到目标节点。校验：已生成、目标为下一层、与当前位置相连（起点连接第一层全部）、未访问。
        /// 成功时更新位置并写入本局记录（地图分支）；失败时通过 reason 说明原因且状态不变。
        /// </summary>
        public static bool TryMoveTo(int nodeIndex, out string reason)
        {
            reason = null;

            if (!IsGenerated)
            {
                reason = "地图尚未生成";
                return false;
            }

            if (nodeIndex < 0 || nodeIndex >= _nodes.Count)
            {
                reason = "节点不存在";
                return false;
            }

            var node = _nodes[nodeIndex];

            if (node.Layer != CurrentLayer + 1)
            {
                reason = "只能移动到下一层节点（目标在第 " + node.Layer + " 层，当前在第 " + CurrentLayer + " 层）";
                return false;
            }

            if (CurrentNodeIndex >= 0)
            {
                var current = _nodes[CurrentNodeIndex];
                if (!current.NextIndexes.Contains(nodeIndex))
                {
                    reason = "目标节点与当前位置不相连";
                    return false;
                }
            }
            // 起点（CurrentNodeIndex == -1）连接第一层所有节点，层校验已覆盖

            if (_visited.Contains(nodeIndex))
            {
                reason = "该节点已访问，不能重复进入";
                return false;
            }

            _visited.Add(nodeIndex);
            _path.Add(nodeIndex);
            CurrentNodeIndex = nodeIndex;

            RunRecord.Log(RecordCategory.MapBranch,
                "移动到 " + node.DisplayName + "（第 " + node.Layer + " 层 / " + RegionMapNode.NodeTypeName(node.Type) + "）");
            return true;
        }

        /// <summary>当前可移动到的节点索引列表（用于界面高亮）。</summary>
        public static List<int> ReachableNext()
        {
            var result = new List<int>();
            if (!IsGenerated) return result;

            for (int i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                if (node.Layer != CurrentLayer + 1) continue;
                if (_visited.Contains(i)) continue;
                if (CurrentNodeIndex >= 0 && !_nodes[CurrentNodeIndex].NextIndexes.Contains(i)) continue;
                result.Add(i);
            }

            return result;
        }

        internal static RegionMapSaveData CaptureSaveData()
        {
            var data = new RegionMapSaveData
            {
                Region = (int)Region,
                LayerCount = LayerCount,
                CurrentNodeIndex = CurrentNodeIndex,
                VisitedIndexes = new List<int>(_visited),
                Path = new List<int>(_path),
                Nodes = new List<RegionMapNodeSaveData>(_nodes.Count)
            };

            foreach (var node in _nodes)
            {
                data.Nodes.Add(new RegionMapNodeSaveData
                {
                    EncounterSeed = node.EncounterSeed,
                    Id = node.Id,
                    Layer = node.Layer,
                    Type = (int)node.Type,
                    DisplayName = node.DisplayName,
                    EnemyPoolIds = node.EnemyPoolIds != null ? (string[])node.EnemyPoolIds.Clone() : new string[0],
                    EventPoolIds = node.EventPoolIds != null ? (string[])node.EventPoolIds.Clone() : new string[0],
                    NextIndexes = new List<int>(node.NextIndexes)
                });
            }

            return data;
        }

        internal static void RestoreSaveData(RegionMapSaveData data)
        {
            Clear();
            Region = (ContentRegion)data.Region;
            LayerCount = data.LayerCount;
            foreach (var saved in data.Nodes)
            {
                var node = new RegionMapNode
                {
                    EncounterSeed = saved.EncounterSeed,
                    Id = saved.Id,
                    Layer = saved.Layer,
                    Type = (NodeType)saved.Type,
                    DisplayName = saved.DisplayName,
                    EnemyPoolIds = (string[])saved.EnemyPoolIds.Clone(),
                    EventPoolIds = (string[])saved.EventPoolIds.Clone()
                };
                node.NextIndexes.AddRange(saved.NextIndexes);
                _nodes.Add(node);
            }

            _visited.AddRange(data.VisitedIndexes);
            _path.AddRange(data.Path);
            CurrentNodeIndex = data.CurrentNodeIndex;
            AssignEncounterSeeds(RunSession.Random);
            IsGenerated = true;
        }

        public static void Clear()
        {
            _nodes.Clear();
            _visited.Clear();
            _path.Clear();
            CurrentNodeIndex = -1;
            IsGenerated = false;
            LayerCount = 0;
            Region = ContentRegion.None;
        }

        // === 内部 ===

        private static string[] PlainsEventPool()
        {
            return new[] { "E01", "E02", "E03", "E04", "E05", "E06", "E07", "E08", "E09", "E10" };
        }

        private static string[] JungleEventPool()
        {
            return new[] { "E11", "E12", "E13", "E14", "E15", "E16", "E17", "E18", "E19", "E20" };
        }

        // 仅为未走过且缺少种子的节点补值。旧档当前入口仍从存档中的随机状态开始。
        private static void AssignEncounterSeeds(GameRandom rng)
        {
            GameRandom.TryCreate(rng.CaptureState(), out var stream, out _);
            foreach (var node in _nodes)
            {
                int seed = stream.Next(1, int.MaxValue);
                if (node.EncounterSeed == 0 && node.Layer > CurrentLayer)
                    node.EncounterSeed = seed;
            }
        }

        private static bool InvalidLayout()
        {
            Clear();
            RunRecord.Log(RecordCategory.General, "地图生成失败：请检查 JourneyRules.MapLayers 的节点类型、列数、精英数量与首领层");
            return false;
        }

        private static void ConnectLayers(int start, int width, bool toBoss, GameRandom rng)
        {
            int next = start + width;
            for (int col = 0; col < width; col++)
                _nodes[start + col].NextIndexes.Add(toBoss ? next : next + col);

            if (toBoss) return;

            // 每对相邻列只加一条斜线，避免相互交叉。
            for (int col = 0; col < width - 1; col++)
            {
                if (rng.Next(2) == 0)
                    _nodes[start + col].NextIndexes.Add(next + col + 1);
                else
                    _nodes[start + col + 1].NextIndexes.Add(next + col);
            }
        }
    }
}
