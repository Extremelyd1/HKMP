// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Hkmp.Game.Client.Entity;
using Hkmp.Game.Settings;
using Hkmp.Networking.Client;
using Hkmp.Ui;
using Hkmp.Util;
using UnityEngine;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Logger = Hkmp.Logging.Logger;
using Object = UnityEngine.Object;

namespace Hkmp.Game.Client;

/// <summary>
/// Spectator mode for boss fights. When the local player dies while a boss is alive and another player in the
/// scene is still standing, the death is postponed: the knight becomes invisible and intangible and the camera
/// follows a teammate. When all bosses in the scene are dead, the spectator is revived with half health. When no
/// teammate is left standing, the postponed death happens for real (shade, bench respawn).
///
/// The "down" state of other players is derived from the existing PlayerDeath packet (which also hides their
/// avatar) and is cleared when they leave the scene or when the boss dies, so no new network packet is needed.
/// </summary>
internal class CoopSpectatorManager {
    /// <summary>
    /// Seconds between scans of the scene for living bosses.
    /// </summary>
    private const float BossScanInterval = 0.25f;

    private static readonly FieldInfo UnlockBossSceneField =
        typeof(HealthManager).GetField("unlockBossScene", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo DieMethod =
        typeof(HeroController).GetMethod("Die", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly NetClient _netClient;
    private readonly ServerSettings _serverSettings;
    private readonly PlayerManager _playerManager;
    private readonly EntityManager _entityManager;

    /// <summary>
    /// IDs of remote players that went down in the current scene.
    /// </summary>
    private readonly HashSet<ushort> _downedPlayers = new();

    /// <summary>
    /// Cache of whether a health manager belongs to a boss.
    /// </summary>
    private readonly Dictionary<HealthManager, bool> _isBossCache = new();

    /// <summary>
    /// Whether the local player is currently spectating.
    /// </summary>
    public bool IsLocalSpectating { get; private set; }

    /// <summary>
    /// The ID of the player being spectated.
    /// </summary>
    private ushort? _spectatedId;

    /// <summary>
    /// The position where the local player went down, used as shade position on a real death.
    /// </summary>
    private Vector3 _downPosition;

    /// <summary>
    /// The layer of the knight before going down.
    /// </summary>
    private int _originalLayer;

    private float _nextBossScan;
    private bool _bossAliveCached;

    public CoopSpectatorManager(
        NetClient netClient,
        ServerSettings serverSettings,
        PlayerManager playerManager,
        EntityManager entityManager
    ) {
        _netClient = netClient;
        _entityManager = entityManager;
        _serverSettings = serverSettings;
        _playerManager = playerManager;
    }

    public void RegisterHooks() {
        _instance = this;
        IL.HeroController.TakeDamage += HeroControllerTakeDamageIL;
        On.HealthManager.Die += HealthManagerOnDie;
        MonoBehaviourUtil.Instance.OnUpdateEvent += OnUpdate;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
    }

    public void DeregisterHooks() {
        IL.HeroController.TakeDamage -= HeroControllerTakeDamageIL;
        On.HealthManager.Die -= HealthManagerOnDie;
        MonoBehaviourUtil.Instance.OnUpdateEvent -= OnUpdate;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;

        if (IsLocalSpectating) {
            var hero = HeroController.instance;
            if (global::GameManager.instance != null &&
                global::GameManager.instance.gameState == GlobalEnums.GameState.PLAYING) {
                // Disconnected while spectating in-game, finish the death so the game state stays consistent
                RealDeath();
            } else if (hero != null) {
                // Quitting to the menu, only undo the spectator changes to the knight
                RestoreHero(hero);
                hero.RegainControl();
            } else {
                IsLocalSpectating = false;
            }
        }

        _downedPlayers.Clear();
        _isBossCache.Clear();
        _diedHealthManagers.Clear();
    }

    /// <summary>
    /// Whether the remote player with the given ID is down (dead or spectating) in the current scene.
    /// </summary>
    public bool IsRemoteDowned(ushort id) {
        return _downedPlayers.Contains(id);
    }

    /// <summary>
    /// Called when a PlayerDeath packet for a remote player is received.
    /// </summary>
    public void OnRemotePlayerDeath(ushort id) {
        _downedPlayers.Add(id);
        Logger.Info($"Player {id} went down");
    }

    /// <summary>
    /// Called when a remote player leaves the local scene.
    /// </summary>
    public void OnRemotePlayerLeftScene(ushort id) {
        _downedPlayers.Remove(id);
    }

    private void OnSceneChanged(UnityEngine.SceneManagement.Scene oldScene, UnityEngine.SceneManagement.Scene newScene) {
        _downedPlayers.Clear();
        _isBossCache.Clear();
        _diedHealthManagers.Clear();
        _firstSeenHp.Clear();
    }

    /// <summary>
    /// Get the player object of a remote player in the scene that is still standing, preferring the given ID.
    /// </summary>
    public GameObject GetStandingRemotePlayer(ushort? preferredId, out ushort id) {
        if (preferredId.HasValue && IsStanding(preferredId.Value, out var preferred)) {
            id = preferredId.Value;
            return preferred;
        }

        foreach (var playerData in _playerManager.GetPlayersInLocalScene()) {
            if (IsStanding(playerData.Id, out var playerObject)) {
                id = playerData.Id;
                return playerObject;
            }
        }

        id = 0;
        return null;
    }

    private bool IsStanding(ushort id, out GameObject playerObject) {
        playerObject = null;
        if (_downedPlayers.Contains(id)) {
            return false;
        }

        playerObject = _playerManager.GetPlayerObject(id);
        return playerObject != null && playerObject.activeInHierarchy;
    }

    /// <summary>
    /// HKMP entity types that are bosses (or boss-like mini-bosses).
    /// </summary>
    private static readonly HashSet<EntityType> BossTypes = new() {
        EntityType.FalseKnight, EntityType.FalseKnightHead, EntityType.GruzMother, EntityType.BroodingMawlek,
        EntityType.BroodingMawlekHead, EntityType.MassiveMossCharger, EntityType.VengeflyKing, EntityType.Hornet,
        EntityType.Uumuu, EntityType.MantisLord, EntityType.SoulWarrior, EntityType.SoulMaster,
        EntityType.SoulMasterPhase2, EntityType.WatcherKnight, EntityType.TheCollector, EntityType.DungDefender,
        EntityType.Flukemarm, EntityType.CrystalGuardian, EntityType.EnragedGuardian, EntityType.Nosk,
        EntityType.BrokenVessel, EntityType.LostKin, EntityType.TraitorLord, EntityType.Oblobble, EntityType.Zote,
        EntityType.Tamer, EntityType.Beast, EntityType.Xero, EntityType.Gorb, EntityType.ElderHu, EntityType.Marmu,
        EntityType.NoEyes, EntityType.Galien, EntityType.Markoth, EntityType.HollowKnight, EntityType.Radiance,
        EntityType.GreyPrinceZote, EntityType.WhiteDefender, EntityType.Grimm, EntityType.NightmareKingGrimm,
        EntityType.HiveKnight, EntityType.PaleLurker, EntityType.SoulTyrant, EntityType.SoulTyrantPhase2,
        EntityType.Oro, EntityType.Mato, EntityType.Sheo, EntityType.Sly, EntityType.PureVessel,
        EntityType.WingedNosk, EntityType.AbsoluteRadiance, EntityType.Kingsmould
    };

    /// <summary>
    /// HP that an enemy has when first seen, at or above which it is considered a boss if no other information is
    /// available (e.g. without full synchronisation).
    /// </summary>
    private const int BossHpThreshold = 200;

    /// <summary>
    /// The HP of each health manager when it was first seen.
    /// </summary>
    private readonly Dictionary<HealthManager, int> _firstSeenHp = new();

    private float _nextHpRecord;

    /// <summary>
    /// Whether the given health manager belongs to a boss: a registered boss entity, a boss that unlocks a Hall of
    /// Gods statue, a boss in a Godhome boss scene, or an enemy with a lot of HP.
    /// </summary>
    private bool IsBoss(HealthManager healthManager, out string reason) {
        reason = null;
        if (_isBossCache.TryGetValue(healthManager, out var cached) && cached) {
            reason = "cached";
            return true;
        }

        if (_entityManager.TryGetEntityType(healthManager.gameObject, out var type) && BossTypes.Contains(type)) {
            reason = $"entity {type}";
        } else if (UnlockBossSceneField != null &&
                   UnlockBossSceneField.GetValue(healthManager) is Object o && o != null) {
            reason = "statue";
        } else if (BossSceneController.IsBossScene && BossSceneController.Instance != null &&
                   BossSceneController.Instance.bosses != null &&
                   System.Array.IndexOf(BossSceneController.Instance.bosses, healthManager) >= 0) {
            reason = "godhome";
        } else if (_firstSeenHp.TryGetValue(healthManager, out var hp) ? hp >= BossHpThreshold
                       : healthManager.hp >= BossHpThreshold) {
            reason = "hp";
        }

        if (reason == null) {
            // Not cached, since the entity might not be registered yet
            return false;
        }

        _isBossCache[healthManager] = true;
        return true;
    }

    /// <summary>
    /// Remember the HP of enemies when they are first seen, so the HP heuristic is not fooled by a damaged boss.
    /// </summary>
    private void RecordFirstSeenHp() {
        if (Time.unscaledTime < _nextHpRecord) {
            return;
        }

        _nextHpRecord = Time.unscaledTime + 1f;
        foreach (var healthManager in Object.FindObjectsOfType<HealthManager>()) {
            if (!_firstSeenHp.ContainsKey(healthManager)) {
                _firstSeenHp[healthManager] = healthManager.hp;
            }
        }
    }

    /// <summary>
    /// Find an alive and active boss in the current scene.
    /// </summary>
    private HealthManager FindAliveBoss(out string reason) {
        reason = null;
        foreach (var healthManager in Object.FindObjectsOfType<HealthManager>()) {
            if (!healthManager.isDead && !_diedHealthManagers.Contains(healthManager) &&
                healthManager.gameObject.activeInHierarchy &&
                IsBoss(healthManager, out reason)) {
                return healthManager;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a boss is alive and active in the current scene.
    /// </summary>
    private bool IsBossAlive() {
        if (Time.unscaledTime < _nextBossScan) {
            return _bossAliveCached;
        }

        _nextBossScan = Time.unscaledTime + BossScanInterval;
        _bossAliveCached = FindAliveBoss(out _) != null;

        return _bossAliveCached;
    }

    /// <summary>
    /// The active instance, used by the IL-patched death call.
    /// </summary>
    private static CoopSpectatorManager _instance;

    /// <summary>
    /// Health managers on which Die was called. Bosses with a special death (e.g. Hornet, who flees) never get
    /// isDead set, so the call itself marks the end of the fight.
    /// </summary>
    private readonly HashSet<HealthManager> _diedHealthManagers = new();

    private void HealthManagerOnDie(
        On.HealthManager.orig_Die orig,
        HealthManager self,
        float? attackDirection,
        AttackTypes attackType,
        bool ignoreEvasion
    ) {
        _diedHealthManagers.Add(self);
        orig(self, attackDirection, attackType, ignoreEvasion);
    }

    /// <summary>
    /// Replace the calls to HeroController.Die() inside TakeDamage with <see cref="DieOrSpectate"/>. Hooking Die
    /// itself does not work reliably, because the tiny iterator stub gets inlined into TakeDamage by the JIT.
    /// </summary>
    private static void HeroControllerTakeDamageIL(ILContext il) {
        try {
            var c = new ILCursor(il);
            var count = 0;
            while (c.TryGotoNext(
                       MoveType.Before,
                       i => i.MatchCall<HeroController>("Die") || i.MatchCallvirt<HeroController>("Die")
                   )) {
                c.Remove();
                c.EmitDelegate<Func<HeroController, IEnumerator>>(DieOrSpectate);
                count++;
            }

            Logger.Info($"Patched {count} death calls in HeroController.TakeDamage for spectating");
        } catch (Exception e) {
            Logger.Error($"Could not patch HeroController.TakeDamage for spectating: {e}");
        }
    }

    /// <summary>
    /// Called instead of HeroController.Die() when the local player takes lethal damage.
    /// </summary>
    private static IEnumerator DieOrSpectate(HeroController hero) {
        var instance = _instance;
        if (instance != null) {
            if (instance.IsLocalSpectating) {
                // Already down, a stray hit must not kill the spectator
                return EmptyEnumerator();
            }

            if (instance.ShouldSpectate()) {
                instance.StartSpectating(hero);
                return EmptyEnumerator();
            }
        }

        return (IEnumerator) DieMethod.Invoke(hero, null);
    }

    private static IEnumerator EmptyEnumerator() {
        yield break;
    }

    private bool ShouldSpectate() {
        Logger.Info(
            $"Local player died, checking spectate: connected={_netClient.IsConnected}, " +
            $"setting={_serverSettings.SpectateOnBossDeath}"
        );
        if (!_netClient.IsConnected || !_serverSettings.SpectateOnBossDeath) {
            return false;
        }

        var currentMapZone = global::GameManager.instance.GetCurrentMapZone();
        if (currentMapZone == "DREAM_WORLD" || currentMapZone == "GODS_GLORY") {
            // Dream deaths do not cost anything, keep the normal behaviour
            Logger.Info($"  Not spectating in map zone {currentMapZone}");
            return false;
        }

        var standing = GetStandingRemotePlayer(null, out var standingId);
        var boss = FindAliveBoss(out var reason);
        Logger.Info(
            $"  Standing teammate: {(standing != null ? standingId.ToString() : "none")}, " +
            $"alive boss: {(boss != null ? $"{boss.name} ({reason})" : "none")}"
        );

        return standing != null && boss != null;
    }

    private void StartSpectating(HeroController hero) {
        IsLocalSpectating = true;
        _downPosition = hero.transform.position;
        _originalLayer = hero.gameObject.layer;

        var target = GetStandingRemotePlayer(null, out var id);
        _spectatedId = id;

        hero.RelinquishControl();
        hero.StopAnimationControl();
        hero.AffectedByGravity(false);
        hero.ResetHardLandingTimer();

        var rigidbody = hero.GetComponent<Rigidbody2D>();
        rigidbody.velocity = Vector2.zero;
        rigidbody.isKinematic = true;

        HeroBox.inactive = true;
        PlayerData.instance.SetBool("isInvincible", true);
        hero.GetComponent<MeshRenderer>().enabled = false;
        // Ignore Raycast, so enemies, hazards and transitions do not interact with the knight
        hero.gameObject.layer = 2;

        // Let the other players know we went down, this plays the death animation and hides our avatar
        _netClient.UpdateManager.SetDeath();

        Logger.Info($"Local player went down in a boss fight, spectating player {id}");
        UiManager.InternalChatBox.AddMessage(
            $"Ты пал. Наблюдаешь за {GetUsername(id)}, пока бой не закончится"
        );

        if (target != null) {
            hero.transform.position = target.transform.position;
        }
    }

    private void OnUpdate() {
        if (_netClient.IsConnected) {
            RecordFirstSeenHp();
        }

        if (IsLocalSpectating) {
            UpdateSpectating();
        } else if (_downedPlayers.Count > 0 && !IsBossAlive()) {
            ReviveDownedRemotePlayers();
        }
    }

    private void UpdateSpectating() {
        var hero = HeroController.instance;
        if (hero == null) {
            return;
        }

        if (!IsBossAlive()) {
            Revive(hero);
            return;
        }

        var target = GetStandingRemotePlayer(_spectatedId, out var id);
        if (target == null) {
            Logger.Info("No player left standing, local player dies");
            UiManager.InternalChatBox.AddMessage("Все пали");
            RealDeath();
            return;
        }

        if (_spectatedId != id) {
            _spectatedId = id;
            UiManager.InternalChatBox.AddMessage($"Наблюдаешь за {GetUsername(id)}");
        }

        // The camera follows the knight, so keep the invisible knight on the spectated player
        hero.transform.position = target.transform.position;
    }

    /// <summary>
    /// Remote players that went down in a boss fight that has now been won are revived on their side, so show
    /// their avatar again.
    /// </summary>
    private void ReviveDownedRemotePlayers() {
        foreach (var id in _downedPlayers) {
            var playerObject = _playerManager.GetPlayerObject(id);
            if (playerObject != null) {
                playerObject.SetActive(true);
            }
        }

        _downedPlayers.Clear();
    }

    private void RestoreHero(HeroController hero) {
        IsLocalSpectating = false;
        _spectatedId = null;

        hero.gameObject.layer = _originalLayer;
        hero.GetComponent<MeshRenderer>().enabled = true;
        HeroBox.inactive = false;
        PlayerData.instance.SetBool("isInvincible", false);

        var rigidbody = hero.GetComponent<Rigidbody2D>();
        rigidbody.isKinematic = false;
        rigidbody.velocity = Vector2.zero;

        hero.StartAnimationControl();
    }

    private void Revive(HeroController hero) {
        RestoreHero(hero);
        ReviveDownedRemotePlayers();

        hero.AffectedByGravity(true);
        hero.RegainControl();

        var playerData = PlayerData.instance;
        var health = Mathf.Max(1, (playerData.GetInt("maxHealth") + 1) / 2);
        hero.AddHealth(health - playerData.GetInt("health"));

        Logger.Info("Boss defeated, local player revived");
        UiManager.InternalChatBox.AddMessage("Босс повержен! Ты возрождён");
    }

    private void RealDeath() {
        var hero = HeroController.instance;
        if (hero == null) {
            IsLocalSpectating = false;
            return;
        }

        RestoreHero(hero);
        // The shade appears where the player went down
        hero.transform.position = _downPosition;

        // Give control back first, so the normal death and respawn flow starts from a regular state
        hero.RegainControl();
        hero.StartCoroutine((IEnumerator) DieMethod.Invoke(hero, null));
    }

    private string GetUsername(ushort id) {
        foreach (var playerData in _playerManager.GetPlayersInLocalScene()) {
            if (playerData.Id == id) {
                return playerData.Username;
            }
        }

        return $"игроком {id}";
    }
}
