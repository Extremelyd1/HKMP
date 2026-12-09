// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Collections.Generic;
using Hkmp.Game.Client.Entity;
using Hkmp.Game.Settings;
using Hkmp.Networking.Client;
using Hkmp.Util;
using UnityEngine;
using Logger = Hkmp.Logging.Logger;

namespace Hkmp.Game.Client;

/// <summary>
/// Co-op balance: scales enemies with the number of players in the scene and makes enemies target the player that
/// hit them last.
///
/// Scaling model (Lanchester's square law): the fighting strength of a side is proportional to the square of its
/// size. With N equal players, the team deals N times the damage and has N times the masks, so to keep the odds of
/// a solo fight the product of enemy HP and enemy damage must grow by N². This is split as
///   enemy HP     × N^(1.5·s)
///   enemy damage × N^(0.5·s)
/// where s is the strength setting (1 = equal odds). A fight then lasts √N times as long as solo.
/// HP is scaled by dividing incoming damage instead of raising the HP pool, so HP-based phase changes of bosses
/// keep happening at the same relative point of the fight. Fractions are carried over between hits.
/// </summary>
internal class CoopBalanceManager {
    /// <summary>
    /// The hazard type of damage that comes from enemies (as opposed to spikes, acid, pits, etc.).
    /// </summary>
    private const int EnemyHazardType = 1;

    private readonly NetClient _netClient;
    private readonly ServerSettings _serverSettings;
    private readonly PlayerManager _playerManager;
    private readonly EntityManager _entityManager;
    private readonly CoopSpectatorManager _spectatorManager;

    /// <summary>
    /// Fraction of damage that has not been applied yet per enemy, due to integer HP.
    /// </summary>
    private readonly Dictionary<HealthManager, float> _enemyDamageCarry = new();

    /// <summary>
    /// Fraction of a mask of damage to the local player that has not been applied yet.
    /// </summary>
    private float _heroDamageCarry;

    /// <summary>
    /// Aggro state of an enemy simulated on this client.
    /// </summary>
    private class AggroState {
        /// <summary>
        /// ID of the remote player to target, or null for the local player.
        /// </summary>
        public ushort? TargetId;
        /// <summary>
        /// The FSMs of the enemy and its children, whose game object variables refer to the target.
        /// </summary>
        public PlayMakerFSM[] Fsms;
    }

    /// <summary>
    /// Aggro state per enemy that has been hit by any player.
    /// </summary>
    private readonly Dictionary<HealthManager, AggroState> _aggro = new();

    public CoopBalanceManager(
        NetClient netClient,
        ServerSettings serverSettings,
        PlayerManager playerManager,
        EntityManager entityManager,
        CoopSpectatorManager spectatorManager
    ) {
        _netClient = netClient;
        _serverSettings = serverSettings;
        _playerManager = playerManager;
        _entityManager = entityManager;
        _spectatorManager = spectatorManager;
    }

    public void RegisterHooks() {
        On.HealthManager.TakeDamage += HealthManagerOnTakeDamage;
        On.HealthManager.ApplyExtraDamage += HealthManagerOnApplyExtraDamage;
        On.HeroController.TakeDamage += HeroControllerOnTakeDamage;
        On.GetHero.OnEnter += GetHeroOnEnter;
        MonoBehaviourUtil.Instance.OnUpdateEvent += OnUpdate;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
    }

    public void DeregisterHooks() {
        On.HealthManager.TakeDamage -= HealthManagerOnTakeDamage;
        On.HealthManager.ApplyExtraDamage -= HealthManagerOnApplyExtraDamage;
        On.HeroController.TakeDamage -= HeroControllerOnTakeDamage;
        On.GetHero.OnEnter -= GetHeroOnEnter;
        MonoBehaviourUtil.Instance.OnUpdateEvent -= OnUpdate;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;

        Reset();
    }

    private void Reset() {
        _enemyDamageCarry.Clear();
        _aggro.Clear();
        _heroDamageCarry = 0f;
    }

    private void OnSceneChanged(UnityEngine.SceneManagement.Scene oldScene, UnityEngine.SceneManagement.Scene newScene) {
        Reset();
    }

    #region Scaling

    /// <summary>
    /// The number of players in the local scene if scaling is active, otherwise 1.
    /// </summary>
    private int GetScalingPlayerCount() {
        if (!_netClient.IsConnected || !_serverSettings.EnemyScaling || _serverSettings.EnemyScalingStrength == 0) {
            return 1;
        }

        // Only players that are still standing count, spectators do not fight
        var count = _spectatorManager.IsLocalSpectating ? 0 : 1;
        foreach (var playerData in _playerManager.GetPlayersInLocalScene()) {
            if (!_spectatorManager.IsRemoteDowned(playerData.Id)) {
                count++;
            }
        }

        return Mathf.Max(1, count);
    }

    /// <summary>
    /// Multiplier for the effective HP of enemies: N^(1.5·s).
    /// </summary>
    private float GetEnemyHealthMultiplier(int playerCount) {
        return Mathf.Pow(playerCount, 1.5f * _serverSettings.EnemyScalingStrength / 100f);
    }

    /// <summary>
    /// Multiplier for the damage that enemies deal to players: N^(0.5·s).
    /// </summary>
    private float GetEnemyDamageMultiplier(int playerCount) {
        return Mathf.Pow(playerCount, 0.5f * _serverSettings.EnemyScalingStrength / 100f);
    }

    /// <summary>
    /// Divide the given damage by the HP multiplier, carrying the fraction over to the next hit on this enemy.
    /// </summary>
    private int ScaleEnemyDamage(HealthManager healthManager, int damage, float multiplier) {
        _enemyDamageCarry.TryGetValue(healthManager, out var carry);

        var exact = damage / multiplier + carry;
        var scaled = Mathf.FloorToInt(exact);
        _enemyDamageCarry[healthManager] = exact - scaled;

        return scaled;
    }

    private void HealthManagerOnTakeDamage(
        On.HealthManager.orig_TakeDamage orig,
        HealthManager self,
        HitInstance hitInstance
    ) {
        UpdateAggro(self, hitInstance);

        var playerCount = GetScalingPlayerCount();
        var damage = Mathf.RoundToInt(hitInstance.DamageDealt * hitInstance.Multiplier);
        if (playerCount > 1 && damage > 0 && hitInstance.DamageDealt > 0 && !self.damageOverride) {
            var scaled = ScaleEnemyDamage(self, damage, GetEnemyHealthMultiplier(playerCount));

            // The game applies RoundToInt(DamageDealt * Multiplier), so pick the multiplier that yields the scaled
            // damage. DamageDealt stays untouched so on-hit effects behave as normal, even for 0 damage.
            hitInstance.Multiplier = scaled / (float) hitInstance.DamageDealt;
        }

        orig(self, hitInstance);
    }

    private void HealthManagerOnApplyExtraDamage(
        On.HealthManager.orig_ApplyExtraDamage orig,
        HealthManager self,
        int damageAmount
    ) {
        var playerCount = GetScalingPlayerCount();
        if (playerCount > 1 && damageAmount > 0) {
            damageAmount = ScaleEnemyDamage(self, damageAmount, GetEnemyHealthMultiplier(playerCount));
        }

        orig(self, damageAmount);
    }

    private void HeroControllerOnTakeDamage(
        On.HeroController.orig_TakeDamage orig,
        HeroController self,
        GameObject go,
        GlobalEnums.CollisionSide damageSide,
        int damageAmount,
        int hazardType
    ) {
        var playerCount = GetScalingPlayerCount();
        if (playerCount <= 1 || hazardType != EnemyHazardType || damageAmount <= 0 || IsFromRemotePlayer(go)) {
            orig(self, go, damageSide, damageAmount, hazardType);
            return;
        }

        var previousCarry = _heroDamageCarry;
        var exact = damageAmount * GetEnemyDamageMultiplier(playerCount) + _heroDamageCarry;
        var scaled = Mathf.FloorToInt(exact);
        _heroDamageCarry = exact - scaled;

        var playerData = PlayerData.instance;
        var healthBefore = playerData.GetInt("health") + playerData.GetInt("healthBlue");

        orig(self, go, damageSide, scaled, hazardType);

        // The hit was ignored (invulnerability frames, shadow dash, parry, etc.), so it should not count
        if (playerData.GetInt("health") + playerData.GetInt("healthBlue") == healthBefore) {
            _heroDamageCarry = previousCarry;
        }
    }

    /// <summary>
    /// Whether the given damaging object belongs to a remote player (PvP damage), which is never scaled.
    /// </summary>
    private bool IsFromRemotePlayer(GameObject go) {
        if (go == null) {
            return false;
        }

        return _playerManager.TryGetPlayerIdByContainer(go.transform.root.gameObject, out _);
    }

    #endregion

    #region Aggro

    /// <summary>
    /// Record the player that hit the given enemy, if the AI of the enemy runs on this client.
    /// </summary>
    private void UpdateAggro(HealthManager healthManager, HitInstance hitInstance) {
        if (!_serverSettings.LastHitterAggro || !_netClient.IsConnected || hitInstance.Source == null) {
            return;
        }

        var root = hitInstance.Source.transform.root.gameObject;

        ushort? attacker;
        if (root.CompareTag("Player")) {
            attacker = null;
        } else if (_playerManager.TryGetPlayerIdByContainer(root, out var id)) {
            attacker = id;
        } else {
            // Unknown source, e.g. a detached spell or the environment, keep the current target
            return;
        }

        if (!_aggro.TryGetValue(healthManager, out var state)) {
            if (attacker == null || !_entityManager.IsLocallySimulatedEntity(healthManager.gameObject)) {
                // Enemies target the local player by default, no need to track until a remote player hits
                return;
            }

            state = new AggroState {
                Fsms = healthManager.GetComponentsInChildren<PlayMakerFSM>(true)
            };
            _aggro[healthManager] = state;
        }

        if (state.TargetId == attacker) {
            return;
        }

        state.TargetId = attacker;
        Logger.Info(
            $"Aggro of '{healthManager.name}' switched to {(attacker.HasValue ? $"player {attacker.Value}" : "local player")}"
        );

        ApplyTarget(state);
    }

    /// <summary>
    /// Get the game object that the given aggro state should target, falling back to the local player.
    /// </summary>
    private GameObject GetTargetObject(AggroState state) {
        if (state.TargetId.HasValue) {
            var playerObject = _playerManager.GetPlayerObject(state.TargetId.Value);
            if (playerObject != null && playerObject.activeInHierarchy &&
                !_spectatorManager.IsRemoteDowned(state.TargetId.Value)) {
                return playerObject;
            }

            // The target left the scene, disconnected or went down, go back to the local player
            state.TargetId = null;
        }

        if (_spectatorManager.IsLocalSpectating) {
            // The local player is down, pick a teammate that is still standing
            var standing = _spectatorManager.GetStandingRemotePlayer(null, out var standingId);
            if (standing != null) {
                state.TargetId = standingId;
                return standing;
            }
        }

        var hero = HeroController.instance;
        return hero != null ? hero.gameObject : null;
    }

    /// <summary>
    /// Point all game object variables of the enemy's FSMs that refer to a player to the current target.
    /// </summary>
    private void ApplyTarget(AggroState state) {
        var target = GetTargetObject(state);
        if (target == null) {
            return;
        }

        var hero = HeroController.instance != null ? HeroController.instance.gameObject : null;

        foreach (var fsm in state.Fsms) {
            if (fsm == null) {
                continue;
            }

            foreach (var variable in fsm.FsmVariables.GameObjectVariables) {
                var value = variable.Value;
                if (value == null || value == target) {
                    continue;
                }

                if (value == hero || _playerManager.IsRemotePlayerObject(value)) {
                    variable.Value = target;
                }
            }
        }
    }

    /// <summary>
    /// Re-apply the target every frame, since FSMs can look up the hero again at any state.
    /// </summary>
    private void OnUpdate() {
        if (_aggro.Count == 0) {
            return;
        }

        List<HealthManager> dead = null;
        foreach (var pair in _aggro) {
            if (pair.Key == null || pair.Key.isDead) {
                (dead ??= new List<HealthManager>()).Add(pair.Key);
                continue;
            }

            ApplyTarget(pair.Value);
        }

        if (dead != null) {
            foreach (var healthManager in dead) {
                _aggro.Remove(healthManager);
                _enemyDamageCarry.Remove(healthManager);
            }
        }
    }

    /// <summary>
    /// Redirect the GetHero FSM action of enemies with a remote target, so newly looked up targets are correct
    /// within the same frame.
    /// </summary>
    private void GetHeroOnEnter(On.GetHero.orig_OnEnter orig, GetHero self) {
        orig(self);

        if (_aggro.Count == 0 || self.Owner == null) {
            return;
        }

        for (var transform = self.Owner.transform; transform != null; transform = transform.parent) {
            var healthManager = transform.GetComponent<HealthManager>();
            if (healthManager == null || !_aggro.TryGetValue(healthManager, out var state)) {
                continue;
            }

            if (state.TargetId.HasValue) {
                var target = GetTargetObject(state);
                if (target != null) {
                    self.storeResult.Value = target;
                }
            }

            return;
        }
    }

    #endregion
}
