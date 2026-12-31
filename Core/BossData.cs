namespace FromCam.Core;

public sealed record BossEntry(
    string Id,
    string Name,
    string Area,
    long PrimaryFlag,
    long[] ExtraClearFlags,
    long[] ExtraSetFlags);

public static class BossCatalog
{
    private static readonly BossEntry[] DsrBosses =
    [
        // Undead Asylum
        new("dsr_asylum", "Asylum Demon", "Undead Asylum", 16, [11815395], []),
        new("dsr_stray", "Stray Demon", "Undead Asylum", 11810900, [], []),

        // Undead Burg & Parish
        new("dsr_taurus", "Taurus Demon", "Undead Burg", 11010901, [], []),
        new("dsr_gargoyles", "Bell Gargoyles", "Undead Parish", 3, [11010000, 11015390, 11015393], []),
        new("dsr_capra", "Capra Demon", "Lower Undead Burg", 11010902, [], []),

        // Depths & Blighttown
        new("dsr_gaping", "Gaping Dragon", "Depths", 2, [], []),
        new("dsr_quelaag", "Chaos Witch Quelaag", "Blighttown", 9, [], []),

        // Darkroot Garden
        new("dsr_butterfly", "Moonlight Butterfly", "Darkroot Garden", 11200900, [11205383], []),
        new("dsr_sif", "Great Grey Wolf Sif", "Darkroot Garden", 5, [], []),

        // Sen's Fortress & Anor Londo
        new("dsr_golem", "Iron Golem", "Sen's Fortress", 11, [], []),
        new("dsr_os", "Ornstein & Smough", "Anor Londo", 12, [], []),
        new("dsr_gwyndolin", "Dark Sun Gwyndolin", "Anor Londo", 11510900, [11510523], []),

        // Painted World of Ariamis
        new("dsr_priscilla", "Crossbreed Priscilla", "Painted World of Ariamis", 4, [1691, 1692, 11100531], []),

        // Catacombs & Tomb of the Giants
        new("dsr_pinwheel", "Pinwheel", "The Catacombs", 6, [], []),
        new("dsr_nito", "Gravelord Nito", "Tomb of the Giants", 7, [206], []), // 206 = Altar of the Gravelord arena bonfire warp

        // New Londo Ruins
        new("dsr_4kings", "Four Kings", "New Londo Ruins", 13, [204], []), // 204 = The Abyss arena bonfire warp

        // Duke's Archives & Crystal Cave
        new("dsr_seath", "Seath the Scaleless", "Crystal Cave", 14, [11705396, 11705397, 219], []), // crystal, tail, arena bonfire warp

        // Demon Ruins & Lost Izalith
        new("dsr_ceaseless", "Ceaseless Discharge", "Demon Ruins", 11410900, [11415379, 11415310, 11415311, 11415312, 11415313, 11415314, 11410801], []),
        new("dsr_firesage", "Demon Firesage", "Demon Ruins", 11410410, [], []),
        new("dsr_centipede", "Centipede Demon", "Demon Ruins", 11410901, [], []),
        new("dsr_boc", "Bed of Chaos", "Lost Izalith", 10, [11410000, 11410200, 11410291, 11410292], []), // orbs + collapsed floor; arena bonfire auto-hides when flag 10 is OFF

        // Kiln of the First Flame
        new("dsr_gwyn", "Gwyn, Lord of Cinder", "Kiln of the First Flame", 15, [], []),

        // Artorias of the Abyss (DLC)
        new("dsr_guardian", "Sanctuary Guardian", "Oolacile (DLC)", 11210000, [], []),
        new("dsr_artorias", "Knight Artorias", "Oolacile (DLC)", 11210001, [], []),
        new("dsr_kalameet", "Black Dragon Kalameet", "Oolacile (DLC)", 11210004, [], []),
        new("dsr_manus", "Manus, Father of the Abyss", "Oolacile (DLC)", 11210002, [212], []), // 212 = Chasm of the Abyss arena bonfire warp
    ];

    private static readonly BossEntry[] SekiroBosses =
    [
        // Ashina Outskirts
        new("sek_gyoubu", "Gyoubu Masataka Oniwa", "Ashina Outskirts", 9301, [11100005], []),
        new("sek_doh", "Demon of Hatred", "Ashina Outskirts", 9313, [11100007], []),
        new("sek_kawarada", "General Naomori Kawarada", "Ashina Outskirts", 11100300, [11107300], []),
        new("sek_ogre1", "Chained Ogre", "Ashina Outskirts", 11100310, [11107310], []),
        new("sek_yamauchi", "General Tenzen Yamauchi", "Ashina Outskirts", 11100301, [11107301], []),
        new("sek_headless_outskirts", "Headless (Outskirts)", "Ashina Outskirts", 11100330, [11107330], []),
        new("sek_shigekichi", "Shigekichi of the Red Guard", "Ashina Outskirts", 11100480, [11107480], []),

        // Hirata Estate
        new("sek_butterfly", "Lady Butterfly", "Hirata Estate", 9302, [11000004], []),
        new("sek_owl_father", "Owl (Father)", "Hirata Estate", 9317, [11000004], []),
        new("sek_enshin", "Shinobi Hunter Enshin of Misen", "Hirata Estate", 11000330, [11007330], []),
        new("sek_juzou1", "Juzou the Drunkard", "Hirata Estate", 11000300, [11007300], []),
        new("sek_juzou2", "Juzou the Drunkard (2nd Memory)", "Hirata Estate", 11000301, [11007301], []),
        new("sek_masanaga_hirata", "Lone Shadow Masanaga (Hirata)", "Hirata Estate", 11000353, [11007353], []),

        // Ashina Castle
        new("sek_genichiro", "Genichiro Ashina", "Ashina Castle", 9303, [11110002], []),
        new("sek_owl", "Great Shinobi Owl", "Ashina Castle", 9308, [11110002], []),
        new("sek_emma", "Emma, the Gentle Blade", "Ashina Castle", 9315, [11110002], []),
        new("sek_isshin_ashina", "Isshin Ashina", "Ashina Castle", 9316, [11110002], []),
        new("sek_bull", "Blazing Bull", "Ashina Castle", 11110440, [], []),
        new("sek_matsumoto", "General Kuranosuke Matsumoto", "Ashina Castle", 11110410, [11117410], []),
        new("sek_jinsuke", "Ashina Elite - Jinsuke Saze", "Ashina Castle", 11110504, [11117504], []),
        new("sek_ogre2", "Chained Ogre (Castle)", "Ashina Castle", 11110620, [11117620], []),
        new("sek_vilehand", "Lone Shadow Vilehand", "Ashina Castle", 11110305, [11117305], []),
        new("sek_masanaga_castle", "Lone Shadow Masanaga (Shrine)", "Ashina Castle", 11110316, [11117316], []),
        new("sek_ujinari", "Ashina Elite - Ujinari Mizuo", "Ashina Castle", 11110511, [11117511], []),
        new("sek_headless_moat", "Headless (Castle Moat)", "Ashina Castle", 11110660, [], []),

        // Ashina Reservoir
        new("sek_isshin_ss", "Isshin, the Sword Saint", "Ashina Reservoir", 9312, [], []),
        new("sek_shigenori", "Leader Shigenori Yamauchi", "Ashina Reservoir", 11120390, [11127390], []),
        new("sek_spears1", "Seven Ashina Spears - Shikibu", "Ashina Reservoir", 11120530, [11127530], []),
        new("sek_longswordsman", "Lone Shadow Longswordsman", "Ashina Reservoir", 11120450, [11127450], []),
        new("sek_spears2", "Seven Ashina Spears - Shume", "Ashina Reservoir", 11120521, [11127521], []),

        // Abandoned Dungeon
        new("sek_shichimen_dungeon", "Shichimen Warrior (Dungeon)", "Abandoned Dungeon", 11300200, [11307200], []),

        // Senpou Temple, Mt. Kongo
        new("sek_monkeys", "Folding Screen Monkeys", "Senpou Temple, Mt. Kongo", 9305, [12000004], []),
        new("sek_armored", "Armored Warrior", "Senpou Temple, Mt. Kongo", 12000400, [12007400], []),
        new("sek_senun", "Long-arm Centipede Sen'un", "Senpou Temple, Mt. Kongo", 12000279, [12007279], []),

        // Sunken Valley
        new("sek_ape", "Guardian Ape", "Sunken Valley", 9304, [11700003], []),
        new("sek_shirafuji", "Snake Eyes Shirafuji", "Sunken Valley", 11700200, [11707200], []),
        new("sek_giraffe", "Long-arm Centipede Giraffe", "Sunken Valley", 11700425, [11707425], []),
        new("sek_headless_valley", "Headless (Sunken Valley)", "Sunken Valley", 11700500, [11707500], []),

        // Ashina Depths
        new("sek_headless_ape", "Headless Ape", "Ashina Depths", 9307, [11700006], []),
        new("sek_monk_ghost", "Corrupted Monk (Illusion)", "Ashina Depths", 9306, [11500003], []),
        new("sek_shirahagi", "Snake Eyes Shirahagi", "Ashina Depths", 11700201, [11707201], []),
        new("sek_shichimen_ape", "Shichimen Warrior (Ape's Burrow)", "Ashina Depths", 11700520, [11707520], []),
        new("sek_tokujiro", "Tokujiro the Glutton", "Ashina Depths", 11500490, [11507490], []),
        new("sek_headless_forest", "Headless (Hidden Forest)", "Ashina Depths", 11500680, [11507680], []),
        new("sek_mist_noble", "Mist Noble", "Ashina Depths", 11500200, [11507200], []),
        new("sek_orin", "O'Rin of the Water", "Ashina Depths", 11500690, [11507690], []),

        // Fountainhead Palace
        new("sek_true_monk", "True Corrupted Monk", "Fountainhead Palace", 9309, [12500001], []),
        new("sek_dragon", "Divine Dragon", "Fountainhead Palace", 9310, [12500005], []),
        new("sek_sakura_bull", "Sakura Bull of the Palace", "Fountainhead Palace", 12500570, [12507570], []),
        new("sek_shizu", "Okami Leader Shizu", "Fountainhead Palace", 12500406, [12507406], []),
        new("sek_shichimen_palace", "Shichimen Warrior (Fountainhead)", "Fountainhead Palace", 12500580, [12507580], []),
        new("sek_headless_palace", "Headless (Fountainhead)", "Fountainhead Palace", 12500550, [12507550], []),
    ];

    private static readonly BossEntry[] Ds3Bosses =
    [
        // Cemetery of Ash & Untended Graves
        new("ds3_iudex", "Iudex Gundyr", "Cemetery of Ash", 14000800, [14000801, 14000002], []),
        new("ds3_champ", "Champion Gundyr", "Untended Graves", 14000830, [14000831, 14000004], []),

        // High Wall of Lothric & Consumed King's Garden
        new("ds3_vordt", "Vordt of the Boreal Valley", "High Wall of Lothric", 13000800, [13000801, 13000002], []),
        new("ds3_dancer", "Dancer of the Boreal Valley", "High Wall of Lothric", 13000890, [13000891, 13000004], []),
        new("ds3_oceiros", "Oceiros, the Consumed King", "Consumed King's Garden", 13000830, [13000831, 13000001], []),

        // Undead Settlement
        new("ds3_greatwood", "Curse-Rotted Greatwood", "Undead Settlement", 13100800, [13100801, 13100001], []),

        // Road of Sacrifices & Farron Keep
        new("ds3_sage", "Crystal Sage", "Road of Sacrifices", 13300850, [13300851, 13300002], []),
        new("ds3_watchers", "Abyss Watchers", "Farron Keep", 13300800, [13300801, 13300001], []),

        // Cathedral of the Deep
        new("ds3_deacons", "Deacons of the Deep", "Cathedral of the Deep", 13500800, [13500801, 13500001], []),

        // Catacombs of Carthus & Smouldering Lake
        new("ds3_wolnir", "High Lord Wolnir", "Catacombs of Carthus", 13800800, [13800801, 13800000], []),
        new("ds3_odk", "Old Demon King", "Smouldering Lake", 13800830, [13800831, 13800004], []),

        // Irithyll & Anor Londo
        new("ds3_pontiff", "Pontiff Sulyvahn", "Irithyll of the Boreal Valley", 13700850, [13700851, 13700001], []),
        new("ds3_aldrich", "Aldrich, Devourer of Gods", "Anor Londo", 13700800, [13700801, 13700002], []),

        // Profaned Capital
        new("ds3_yhorm", "Yhorm the Giant", "Profaned Capital", 13900800, [13900801, 13900001], []),

        // Lothric Castle & Grand Archives
        new("ds3_dsa", "Dragonslayer Armour", "Lothric Castle", 13010800, [13010801, 13010001], []),
        new("ds3_princes", "Lothric, Younger Prince", "Grand Archives", 13410830, [13410831, 13410000], []),

        // Archdragon Peak
        new("ds3_wyvern", "Ancient Wyvern", "Archdragon Peak", 13200800, [13200801], []),
        new("ds3_nameless", "Nameless King", "Archdragon Peak", 13200850, [13200851, 13200001], []),

        // Kiln of the First Flame
        new("ds3_soc", "Soul of Cinder", "Kiln of the First Flame", 14100800, [14100801], []),

        // Ashes of Ariandel (DLC)
        new("ds3_friede", "Sister Friede", "Painted World of Ariandel (DLC)", 14500800, [14500801, 14500000], []),
        new("ds3_gravetender", "Champion's Gravetender", "Painted World of Ariandel (DLC)", 14500860, [14500861, 14500006], []),

        // The Ringed City (DLC)
        new("ds3_demon_prince", "Demon Prince", "The Dreg Heap (DLC)", 15000800, [15000801, 15000000], []),
        new("ds3_halflight", "Halflight, Spear of the Church", "The Ringed City (DLC)", 15100800, [15100801, 15100000], []),
        new("ds3_midir", "Darkeater Midir", "The Ringed City (DLC)", 15100850, [15100851, 15100001], []),
        new("ds3_gael", "Slave Knight Gael", "The Ringed City (DLC)", 15110800, [15110801, 15110000], []),
    ];

    // DS2: SotFS — PrimaryFlag = BossCounters offset ([[[[GameManagerImp]+0x70]+0x28]+0x20]+0x08] + offset);
    // ExtraClearFlags = [BossBattleParam.bossDestructionFlagId] cleared via EventFlagManager::SetEventFlag.
    private static readonly BossEntry[] Ds2Bosses =
    [
        // Forest of Fallen Giants
        new("ds2_last_giant", "The Last Giant", "Forest of Fallen Giants", 0x7C, [110000081], []),
        new("ds2_pursuer", "The Pursuer", "Forest of Fallen Giants", 0x70, [110000086], []),
        new("ds2_giant_lord", "Giant Lord", "Memory of Jeigh", 0x80, [210000081], []),

        // Heide's Tower of Flame & Cathedral of Blue
        new("ds2_dragonrider", "Dragonrider", "Heide's Tower of Flame", 0x4C, [131000081], []),
        new("ds2_old_dragonslayer", "Old Dragonslayer", "Cathedral of Blue", 0x50, [131000086], []),

        // No-man's Wharf
        new("ds2_flexile", "Flexile Sentry", "No-man's Wharf", 0x54, [118000081], []),

        // The Lost Bastille, Belfry Luna & Sinner's Rise
        new("ds2_ruin_sentinels", "Ruin Sentinels", "The Lost Bastille", 0x58, [116000081], []),
        new("ds2_gargoyles", "Belfry Gargoyles", "Belfry Luna", 0xA8, [116000091], []),
        new("ds2_lost_sinner", "The Lost Sinner", "Sinner's Rise", 0x5C, [116000086], []),

        // Huntsman's Copse & Undead Purgatory
        new("ds2_skeleton_lords", "Skeleton Lords", "Huntsman's Copse", 0x38, [123000086], []),
        new("ds2_chariot", "Executioner's Chariot", "Undead Purgatory", 0x34, [123000081], []),

        // Harvest Valley & Earthen Peak
        new("ds2_covetous", "Covetous Demon", "Earthen Peak", 0x3C, [117000081], []),
        new("ds2_mytha", "Mytha, the Baneful Queen", "Earthen Peak", 0x40, [117000091], []),

        // Iron Keep
        new("ds2_smelter", "Smelter Demon", "Iron Keep", 0x60, [119000081], []),
        new("ds2_old_iron_king", "Old Iron King", "Iron Keep", 0x30, [119000086], []),

        // Shaded Woods, Doors of Pharros & Brightstone Cove Tseldora
        new("ds2_najka", "Scorpioness Najka", "Shaded Woods", 0x44, [132000081], []),
        new("ds2_rat_authority", "Royal Rat Authority", "Doors of Pharros", 0x6C, [133000081], []),
        new("ds2_congregation", "Prowling Magus & Congregation", "Brightstone Cove Tseldora", 0xA4, [114000096], []),
        new("ds2_freja", "The Duke's Dear Freja", "Brightstone Cove Tseldora", 0x2C, [114000081], []),

        // Grave of Saints & Black Gulch
        new("ds2_rat_vanguard", "Royal Rat Vanguard", "Grave of Saints", 0x64, [134000081], []),
        new("ds2_rotten", "The Rotten", "Black Gulch", 0x68, [125000081], []),

        // Drangleic Castle & Throne of Want
        new("ds2_twin_dragonriders", "Twin Dragonriders", "Drangleic Castle", 0xA0, [221000081], []),
        new("ds2_lgk", "Looking Glass Knight", "Drangleic Castle", 0x48, [221000086], []),
        new("ds2_throne_duo", "Throne Watcher & Defender", "Throne of Want", 0x88, [221000091], []),
        new("ds2_nashandra", "Nashandra", "Throne of Want", 0x84, [221000096], []),
        new("ds2_aldia", "Aldia, Scholar of the First Sin", "Throne of Want", 0x118, [221000006], []),

        // Shrine of Amana & Undead Crypt
        new("ds2_demon_of_song", "Demon of Song", "Shrine of Amana", 0x28, [211000081], []),
        new("ds2_velstadt", "Velstadt, the Royal Aegis", "Undead Crypt", 0x8C, [224000081], []),
        new("ds2_vendrick", "Vendrick", "Undead Crypt", 0x98, [224000086], []),

        // Aldia's Keep & Dragon Shrine
        new("ds2_guardian_dragon", "Guardian Dragon", "Aldia's Keep", 0x78, [115000081], []),
        new("ds2_ancient_dragon", "Ancient Dragon", "Dragon Shrine", 0x94, [127000081], []),

        // Dark Chasm of Old
        new("ds2_darklurker", "Darklurker", "Dark Chasm of Old", 0x9C, [403000081], []),

        // Crown of the Sunken King (DLC)
        new("ds2_elana", "Elana, the Squalid Queen", "Shulva, Sanctum City (DLC)", 0xC8, [535000081], []),
        new("ds2_sinh", "Sinh, the Slumbering Dragon", "Shulva, Sanctum City (DLC)", 0xD4, [535000096], []),
        new("ds2_gank_squad", "Afflicted Graverobber, Varg & Cerah", "Cave of the Dead (DLC)", 0xF4, [535000091], []),

        // Crown of the Old Iron King (DLC)
        new("ds2_fume_knight", "Fume Knight", "Brume Tower (DLC)", 0xCC, [536000081], []),
        new("ds2_sir_alonne", "Sir Alonne", "Memory of the Old Iron King (DLC)", 0xF8, [536000086], []),
        new("ds2_blue_smelter", "Smelter Demon (Blue)", "Iron Passage (DLC)", 0xFC, [536000091], []),

        // Crown of the Ivory King (DLC)
        new("ds2_aava", "Aava, the King's Pet", "Frozen Eleum Loyce (DLC)", 0xD0, [537000081], []),
        new("ds2_ivory_king", "Burnt Ivory King", "The Old Chaos (DLC)", 0x104, [537000086], []),
        new("ds2_lud_zallen", "Lud & Zallen, the King's Pets", "Frigid Outskirts (DLC)", 0x108, [537000091], []),
    ];

    private static readonly BossEntry[] BbBosses =
    [
        // Central Yharnam (m24_01)
        new("bb_cleric", "Cleric Beast", "Central Yharnam", 12411700, [2411, 9456, 12417840, 12417850], []),
        new("bb_gascoigne", "Father Gascoigne", "Central Yharnam", 12411800, [2412, 9457, 12417860, 12417870], []),

        // Cathedral Ward (m24_00)
        new("bb_amelia", "Vicar Amelia", "Cathedral Ward", 12401800, [2400, 2401, 2402, 9455, 12407820, 12407830], []),

        // Old Yharnam (m23_00)
        new("bb_bsb", "Blood-starved Beast", "Old Yharnam", 12301800, [2300, 9453, 12307820, 12307830], []),
        new("bb_paarl", "Darkbeast Paarl", "Old Yharnam", 12301700, [2301, 9454, 12307840, 12307850], []),

        // Hemwick Charnel Lane (m22_00)
        new("bb_witch", "The Witch of Hemwick", "Hemwick Charnel Lane", 12201800, [2200, 9452, 12207820, 12207830], []),

        // Forbidden Woods (m27_00)
        new("bb_shadows", "Shadow of Yharnam", "Forbidden Woods", 12701800, [2700, 2701, 9463, 12707820, 12707830], []),

        // Byrgenwerth (m32_00)
        new("bb_rom", "Rom, the Vacuous Spider", "Byrgenwerth", 13201800, [3200, 9465, 13207860, 13207870], []),

        // Yahar'gul, Unseen Village (m28_00)
        new("bb_one_reborn", "The One Reborn", "Yahar'gul, Unseen Village", 12801800, [2800, 9464, 12807840, 12807850], []),

        // Forsaken Castle Cainhurst (m25_00)
        new("bb_logarius", "Martyr Logarius", "Forsaken Castle Cainhurst", 12501800, [2500, 9460, 12507820, 12507830], []),

        // Upper Cathedral Ward (m24_02)
        new("bb_emissary", "Celestial Emissary", "Upper Cathedral Ward", 12421700, [2420, 9458, 12427820, 12427830], []),
        new("bb_ebrietas", "Ebrietas, Daughter of the Cosmos", "Upper Cathedral Ward", 12421800, [2421, 9459, 12427840, 12427850], []),

        // Nightmare Frontier (m33_00)
        new("bb_amygdala", "Amygdala", "Nightmare Frontier", 13301800, [3300, 9466, 13307820, 13307830], []),

        // Nightmare of Mensis (m26_00)
        new("bb_micolash", "Micolash, Host of the Nightmare", "Nightmare of Mensis", 12601850, [12601851, 12601852, 12601853, 12601854, 12601855, 12604857, 12604858, 2600, 9461, 12607840, 12607850], []),
        new("bb_wet_nurse", "Mergo's Wet Nurse", "Nightmare of Mensis", 12601800, [12604808, 2601, 9462, 12607860, 12607870], []),

        // Hunter's Dream (m21_00)
        new("bb_gehrman", "Gehrman, the First Hunter", "Hunter's Dream", 12101800, [12104809], []),
        new("bb_moon_presence", "Moon Presence", "Hunter's Dream", 12101850, [12104859], []),

        // The Old Hunters (DLC)
        new("bb_ludwig", "Ludwig, the Accursed / Holy Blade", "The Hunter's Nightmare (DLC)", 13401800, [3400, 3401, 3402, 3403, 9471, 13407840, 13407850], []),
        new("bb_laurence", "Laurence, the First Vicar", "The Hunter's Nightmare (DLC)", 13401850, [13407860, 13407870], []),
        new("bb_failures", "Living Failures", "Research Hall (DLC)", 13501850, [3517, 13507820, 13507830], []),
        new("bb_maria", "Lady Maria of the Astral Clocktower", "Astral Clocktower (DLC)", 13501800, [3510, 3511, 3512, 3513, 13507840, 13507850], []),
        new("bb_kos", "Orphan of Kos", "Fishing Hamlet (DLC)", 13601800, [3600, 13607840, 13607850], []),
    ];

    public static IReadOnlyList<BossEntry> GetBosses(string gameId) => gameId switch
    {
        "dsr" => DsrBosses,
        "ds2_sotfs" => Ds2Bosses,
        "elden_ring" => EldenRingBosses.All,
        "sekiro" => SekiroBosses,
        "ds3" => Ds3Bosses,
        "bloodborne" => BbBosses,
        _ => []
    };
}
