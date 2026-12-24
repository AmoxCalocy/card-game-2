using System;
using System.Collections.Generic;

namespace OneJourney.Core
{
    /// <summary>可安全恢复的战役检查点类型。</summary>
    public enum SaveCheckpointKind
    {
        None = 0,
        Map = 1,
        NodeEntry = 2,
        Camp = 3
    }

    [Serializable]
    public sealed class CampaignSaveData
    {
        public int Checkpoint;
        public long SavedUtcTicks;
        public int Seed;
        public GameRandomState Random;
        public long ElapsedSeconds;
        public CampaignResourceSaveData Resources;
        public CampaignDeckSaveData Deck;
        public List<PartnerSaveData> Partners;
        public List<string> ActivePartnerIds;
        public int PlayerPosition; // 1 至队伍人数，旧存档缺少此字段时为 0。
        public List<string> RelicIds;
        public bool HasLoadout;
        public List<string> ActiveCards;
        public List<string> EquippedRelicIds;
        public List<string> BuildingIds;
        public List<string> EventFlags;
        public CampaignFlagSaveData Flags;
        public RegionMapSaveData Map;
        public List<RunRecordSaveData> RunRecords;
    }

    [Serializable]
    public sealed class CampaignResourceSaveData
    {
        public int Food;
        public int Wealth;
        public int Reputation;
        public int Materials;
        public int Risk;
        // 旧存档缺失该字段时为 0，即按当时疾病修正后的生命上限恢复。
        public int PlayerMissingHp;
        public int PlayerFatigue;
        public int PlayerDisease;
        public bool AmbushPending;
    }

    [Serializable]
    public sealed class CampaignDeckSaveData
    {
        public List<string> Cards;
        public List<string> UpgradedCardIds;
    }

    [Serializable]
    public sealed class PartnerSaveData
    {
        public string Id;
        public int CurrentHp;
        public bool IsRecruited;
        public int RecruitmentDeclines;
        public int Loyalty;
        public int Disease;
        public int Fatigue;
    }

    [Serializable]
    public sealed class CampaignFlagSaveData
    {
        public bool GrasslandBossDefeated;
        public bool JungleEliteDefeated;
        public bool SecondRelicSlotUnlocked;
        public CampAction UsedCampAction;
        public bool SharpenPending;
        public bool EquipPending;
        public bool CampBonusUsedThisRegion;
        public bool EventWealthBonusUsedThisRegion;
        public bool FreeUpgradePending;
        public bool RelicCampFoodUsedThisRegion;
        public bool RelicClinicUsedThisRegion;
        public bool RelicEventWealthUsedThisRegion;
    }

    [Serializable]
    public sealed class RegionMapSaveData
    {
        public int LayerCount;
        public int Region;
        public int CurrentNodeIndex;
        public List<int> VisitedIndexes;
        public List<int> Path;
        public List<RegionMapNodeSaveData> Nodes;
    }

    [Serializable]
    public sealed class RegionMapNodeSaveData
    {
        public int EncounterSeed;
        public string Id;
        public int Layer;
        public int Type;
        public string DisplayName;
        public string[] EnemyPoolIds;
        public string[] EventPoolIds;
        public List<int> NextIndexes;
    }

    [Serializable]
    public sealed class RunRecordSaveData
    {
        public int Category;
        public string Detail;
    }
}
