/**
 * GM（Game Master）调试管理器
 *
 * 仅微信/抖音开发者工具（platform === devtools）可用；真机一律禁用。
 * 开发者工具内自动激活；也可在标题页顶栏标题区连点 5 次手动激活。
 */
import { EventBus } from '@/core/EventBus';
import { Platform } from '@/core/PlatformService';
import { SceneManager } from '@/core/SceneManager';
import { CloudSyncManager } from '@/managers/CloudSyncManager';
import { ChapterMapLayoutStore } from '@/game/chapterMapLayoutStore';
import { PlayerData } from '@/game/PlayerData';
import { clearTowerRankSync } from '@/game/rankService';
import { MAX_PET_STAR } from '@/balance/growth';
import { PET_AWAKEN_STAR } from '@/config/Assets';
import { PET_MAP } from '@/balance/pets';
import { AD_PLACEMENTS, AD_PLACEMENT_IDS } from '@/balance/monetization';
import {
  MAIN_CHAPTER_COUNT, STAGES, formatStageShortLabel,
} from '@/balance/stages';

const GM_STORAGE_KEY = 'xiaochu2_gm';

export interface GMCommand {
  id: string;
  group: string;
  name: string;
  desc: string;
  execute: () => string;
}

class GMManagerClass {
  private _enabled = false;
  private readonly _runtimeAllowed: boolean;
  private _tapCount = 0;
  private _lastTapTime = 0;
  private _commands: GMCommand[] = [];
  private _instantClearHandler: (() => string) | null = null;
  /** 连击特效探针，默认关：调完特效就该收起来，不然一直挂在战斗界面碍事 */
  private _comboProbe = false;
  private _comboProbeHandler: ((on: boolean) => void) | null = null;

  get isRuntimeAllowed(): boolean { return this._runtimeAllowed; }
  get isEnabled(): boolean { return this._runtimeAllowed && this._enabled; }
  get isComboProbeEnabled(): boolean { return this.isEnabled && this._comboProbe; }
  get commands(): readonly GMCommand[] { return this._commands; }

  get groups(): string[] {
    const seen = new Set<string>();
    const ordered: string[] = [];
    for (const cmd of this._commands) {
      if (!seen.has(cmd.group)) {
        seen.add(cmd.group);
        ordered.push(cmd.group);
      }
    }
    return ordered;
  }

  getCommandsByGroup(group: string): GMCommand[] {
    return this._commands.filter((c) => c.group === group);
  }

  constructor() {
    this._runtimeAllowed = Platform.isDevtools;
    this._registerCommands();
    this._loadState();
  }

  /** 标题页顶栏标题区连点激活 */
  onTitleTap(): void {
    if (!this._runtimeAllowed) return;
    const now = Date.now();
    if (now - this._lastTapTime > 1500) this._tapCount = 1;
    else this._tapCount++;
    this._lastTapTime = now;
    if (this._tapCount >= 5) {
      this._tapCount = 0;
      this._enabled = true;
      this._saveState();
      console.log('[GM] GM 模式已激活');
      EventBus.emit('gm:activated');
      EventBus.emit('gm:open');
    }
  }

  openPanel(): void {
    if (!this._runtimeAllowed) {
      console.warn('[GM] 真机环境禁用 GM');
      return;
    }
    if (!this._enabled) {
      console.warn('[GM] GM 未激活：标题页顶栏标题连点 5 次');
      return;
    }
    EventBus.emit('gm:open');
  }

  executeCommand(id: string): string {
    if (!this._runtimeAllowed) return '真机环境禁用 GM';
    if (!this._enabled) return 'GM 未激活';
    const cmd = this._commands.find((c) => c.id === id);
    if (!cmd) return `未知指令: ${id}`;
    try {
      const result = cmd.execute();
      console.log(`[GM] ${cmd.name} → ${result}`);
      return result;
    } catch (e) {
      const msg = `执行失败: ${e}`;
      console.error(`[GM] ${cmd.name}:`, e);
      return msg;
    }
  }

  /** 战斗场景注册一键通关回调（onEnter 注册，onExit 清除） */
  registerInstantClearHandler(fn: () => string): void {
    this._instantClearHandler = fn;
  }

  unregisterInstantClearHandler(): void {
    this._instantClearHandler = null;
  }

  /** 战斗场景注册连击探针显隐回调，面板里切换后立即生效，不必重进战斗 */
  registerComboProbeHandler(fn: (on: boolean) => void): void {
    this._comboProbeHandler = fn;
  }

  unregisterComboProbeHandler(): void {
    this._comboProbeHandler = null;
  }

  /**
   * 解锁到指定关（目标关可打，之前主线全部 3★）。
   * 刷新首页并切到目标章。
   */
  unlockToStage(chapter: number, index: number): string {
    if (!this.isEnabled) return 'GM 未激活';
    const ch = Math.max(1, Math.min(MAIN_CHAPTER_COUNT, Math.floor(chapter)));
    const idx = Math.max(1, Math.min(8, Math.floor(index)));
    const stage = STAGES.find((s) => s.chapter === ch && s.index === idx);
    if (!stage) return `无效关卡 ${ch}-${idx}`;

    PlayerData.load();
    const r = PlayerData.gmUnlockUpTo(ch, idx);
    EventBus.emit('gm:focusChapter', ch);
    EventBus.emit('home:refresh');
    const label = formatStageShortLabel(stage);
    const petBit = r.petsGranted > 0 ? `，Boss 宠 +${r.petsGranted}` : '';
    Platform.showToast(`已解锁 ${label}`, 'success');
    return `可打 ${label}（新标 ${r.cleared} 关${petBit}）`;
  }

  /**
   * 清空全部引导进度（含秘境 / 通天塔的解锁通告），回首页重新走一遍。
   *
   * 引导天生只能看一次，改完却必须验：没有这个开关，唯一的验证办法是清档，
   * 而清档会连带丢掉用来复现问题的那份进度，等于每次调引导都要从第 1 关重打。
   */
  resetTutorial(): string {
    if (!this.isEnabled) return 'GM 未激活';
    PlayerData.load();
    PlayerData.gmResetTutorial();
    EventBus.emit('home:refresh');
    Platform.showToast('引导已重置，回首页重看', 'success');
    return '已清空引导进度（含解锁通告）';
  }

  /** 标准化 GM 一键彻底清档（本地存档与缓存全清 + 云端存档与云榜文档删除 + 重回第 1 关新手态） */
  async wipeAllSave(): Promise<{ ok: boolean; message: string }> {
    if (!this._runtimeAllowed || !this._enabled) {
      return { ok: false, message: '当前无 GM 权限' };
    }
    clearTowerRankSync();
    PlayerData.gmWipeSave(false);
    const remote = await CloudSyncManager.wipeRemoteAndLocal();
    const ok = !remote.available || remote.success;
    const message = !remote.available
      ? '已完成本地彻底清档，已重置为第 1 关新手号'
      : remote.success
        ? '已完成本地 + 云端彻底清档，已重置为第 1 关新手号！'
        : `本地已彻底清档，但云端清除失败（${remote.error || '网络异常'}）`;
    if (ok) {
      EventBus.emit('gm:close');
      SceneManager.switchTo('title', { chapter: 1 });
    }
    Platform.showToast(message, ok ? 'success' : 'none');
    return { ok, message };
  }

  /** 解锁路径后直接进编队开战 */
  enterStage(chapter: number, index: number): string {
    const ch = Math.max(1, Math.min(MAIN_CHAPTER_COUNT, Math.floor(chapter)));
    const idx = Math.max(1, Math.min(8, Math.floor(index)));
    const msg = this.unlockToStage(ch, idx);
    if (msg.startsWith('GM') || msg.startsWith('无效')) return msg;
    const stage = STAGES.find((s) => s.chapter === ch && s.index === idx);
    if (!stage) return msg;
    EventBus.emit('gm:close');
    SceneManager.switchTo('team', { stageId: stage.id });
    return `${msg} → 已进编队`;
  }

  private _registerCommands(): void {
    this._commands.push({
      id: 'open_tower_rank',
      group: '通天塔',
      name: '打开排行榜',
      desc: '打开通天塔总榜弹窗（抖音走开放数据域，开发者工具写入 test 分区）',
      execute: () => {
        clearTowerRankSync();
        EventBus.emit('rank:open');
        return '已打开通天塔排行';
      },
    });
    this._commands.push({
      id: 'toggle_map_edit',
      group: '主界面',
      name: '编辑关卡位置',
      desc: '切换主线节点拖拽编辑',
      execute: () => {
        EventBus.emit('gm:mapEditToggle');
        EventBus.emit('gm:close');
        return '已进入关卡位置编辑（再点一次可退出）';
      },
    });
    this._commands.push({
      id: 'export_map_layout',
      group: '主界面',
      name: '导出关卡布局',
      desc: '控制台输出 JSON + bundled TS',
      execute: () => {
        const counts = ChapterMapLayoutStore.listSavedCounts();
        if (!counts.length) {
          Platform.showModal('导出关卡布局', '暂无已保存布局。\n请先进入编辑模式，拖好节点后点「保存布局」。');
          Platform.showToast('暂无已保存布局', 'none');
          return '暂无已保存布局，请先保存后再导出';
        }
        const report = ChapterMapLayoutStore.exportReport();
        console.warn('[GM] 关卡地图布局导出\n', report);
        Platform.showModal(
          '导出成功',
          `已保存 ${counts.join(' / ')} 关布局。\n控制台已输出一条合并日志，复制 TS 段落到 chapterMapBundledLayouts.ts。`,
        );
        Platform.showToast(`已导出 ${counts.length} 套布局`, 'success');
        return `已导出 ${counts.join('/')} 关布局，见控制台一条合并日志`;
      },
    });
    this._commands.push({
      id: 'instant_clear',
      group: '战斗',
      name: '跳过本波',
      desc: '跳过当前波；末波则结算通关（战斗中）',
      execute: () => {
        if (!this._instantClearHandler) return '请进入战斗后使用';
        return this._instantClearHandler();
      },
    });
    // 用 getter 让标签跟着状态走：开关类指令看不到当前状态，很容易反复点错
    const self = this;
    this._commands.push({
      id: 'toggle_combo_probe',
      group: '战斗',
      get name(): string {
        return `连击特效探针（当前${self._comboProbe ? '开' : '关'}）`;
      },
      desc: '战斗内左上角档位按钮条，可直接点出 3~18 连特效',
      execute: () => {
        this._comboProbe = !this._comboProbe;
        this._saveState();
        this._comboProbeHandler?.(this._comboProbe);
        EventBus.emit('gm:close');
        return this._comboProbe
          ? '已开启：战斗内左上角出现 3/6/9/12/15/18 与连播'
          : '已关闭：按钮条已收起';
      },
    });

    // ── 养成调试：灵玉 / 经验 / 碎片 / 快速升星（测觉醒头像等）──
    this._commands.push({
      id: 'coins_plus_10k',
      group: '养成',
      name: '灵宠币 +1万',
      desc: '测商店兑换 / 图鉴招募',
      execute: () => this._addCoins(10_000),
    });
    this._commands.push({
      id: 'lingyu_plus_10k',
      group: '养成',
      name: '灵玉 +1万',
      desc: '大量召唤压测',
      execute: () => this._addLingyu(10_000),
    });
    this._commands.push({
      id: 'exp_plus_100k',
      group: '养成',
      name: '经验 +10万',
      desc: '全局经验池，测灵宠升级',
      execute: () => this._addExp(100_000),
    });
    this._commands.push({
      id: 'shards_owned_plus_50',
      group: '养成',
      name: '已拥有碎片 +50',
      desc: '每只已拥有灵宠 +50 碎片',
      execute: () => this._addShardsToOwned(50),
    });
    this._commands.push({
      id: 'shards_owned_plus_200',
      group: '养成',
      name: '已拥有碎片 +200',
      desc: '每只已拥有灵宠 +200 碎片',
      execute: () => this._addShardsToOwned(200),
    });
    this._commands.push({
      id: 'shards_team_next_star',
      group: '养成',
      name: '编队补齐下一星碎片',
      desc: '编队刚好补足升一星碎片',
      execute: () => this._fillTeamNextStarShards(),
    });
    this._commands.push({
      id: 'team_star_awaken',
      group: '养成',
      name: `编队升到 ${PET_AWAKEN_STAR}★（觉醒脸）`,
      desc: `补碎片并升到 ${PET_AWAKEN_STAR}★`,
      execute: () => this._starUpTeamTo(PET_AWAKEN_STAR),
    });
    this._commands.push({
      id: 'team_star_max',
      group: '养成',
      name: `编队升到 ${MAX_PET_STAR}★`,
      desc: '补碎片并升到满星',
      execute: () => this._starUpTeamTo(MAX_PET_STAR),
    });
    this._commands.push({
      id: 'universal_plus_500',
      group: '养成',
      name: '通用碎片 +500',
      desc: '测升星折算（UR 2:1）',
      execute: () => {
        PlayerData.load();
        PlayerData.addUniversalShards(500);
        return `通用碎片 = ${PlayerData.universalShards}`;
      },
    });
    this._commands.push({
      id: 'stamina_fill',
      group: '养成',
      name: '体力回满 +999',
      desc: '连续验关免体力门禁',
      execute: () => {
        PlayerData.load();
        PlayerData.addStamina(999);
        return `体力 = ${PlayerData.stamina}/${PlayerData.staminaMax}`;
      },
    });
    this._commands.push({
      id: 'ads_reset',
      group: '养成',
      name: '广告次数重置',
      desc: '清空今日广告位计数',
      execute: () => {
        PlayerData.load();
        PlayerData.resetAdUsage();
        const left = AD_PLACEMENT_IDS
          .map((id) => `${AD_PLACEMENTS[id].name}${PlayerData.adUsesLeft(id)}`)
          .join(' ');
        return `已重置：${left}`;
      },
    });
    this._commands.push({
      id: 'wipe_save',
      group: '存档重置',
      name: '一键清档（本地+云端重置为新手号）',
      desc: '高危：需二次确认，彻底清空本地与云端全部进度与排行恢复第 1 关新手号',
      execute: () => '请在弹窗中确认彻底清档',
    });
  }

  private _addLingyu(amount: number): string {
    PlayerData.load();
    PlayerData.addLingyu(amount);
    EventBus.emit('home:refresh');
    Platform.showToast(`灵玉 +${amount}`, 'success');
    return `灵玉 = ${PlayerData.lingyu}`;
  }

  private _addCoins(amount: number): string {
    PlayerData.load();
    PlayerData.addCoins(amount);
    EventBus.emit('home:refresh');
    Platform.showToast(`灵宠币 +${amount}`, 'success');
    return `灵宠币 = ${PlayerData.coins}`;
  }

  private _addExp(amount: number): string {
    PlayerData.load();
    PlayerData.addExp(amount);
    EventBus.emit('home:refresh');
    Platform.showToast(`经验 +${amount}`, 'success');
    return `经验 = ${PlayerData.exp}`;
  }

  private _addShardsToOwned(amount: number): string {
    PlayerData.load();
    const ids = PlayerData.ownedPets;
    if (ids.length === 0) return '暂无已拥有灵宠';
    for (const id of ids) PlayerData.addShards(id, amount);
    const sample = ids.slice(0, 3).map((id) => {
      const name = PET_MAP.get(id)?.name ?? id;
      return `${name}${PlayerData.petShards(id)}`;
    });
    return `已给 ${ids.length} 只 +${amount} 碎片；例：${sample.join(' / ')}`;
  }

  private _fillTeamNextStarShards(): string {
    PlayerData.load();
    const parts: string[] = [];
    for (const id of PlayerData.team) {
      if (!PlayerData.isOwned(id)) continue;
      const cost = PlayerData.starUpCost(id);
      const name = PET_MAP.get(id)?.name ?? id;
      if (cost === null) {
        parts.push(`${name}=满星`);
        continue;
      }
      const have = PlayerData.petShards(id);
      const need = Math.max(0, cost - have);
      if (need > 0) PlayerData.addShards(id, need);
      parts.push(`${name}+${need}→${PlayerData.petShards(id)}/${cost}`);
    }
    return parts.length ? parts.join('；') : '编队为空';
  }

  /** 编队补碎片并连续升星到 target（含） */
  private _starUpTeamTo(target: number): string {
    PlayerData.load();
    const goal = Math.max(1, Math.min(MAX_PET_STAR, target));
    const parts: string[] = [];
    for (const id of PlayerData.team) {
      if (!PlayerData.isOwned(id)) continue;
      const name = PET_MAP.get(id)?.name ?? id;
      let guard = MAX_PET_STAR + 2;
      while (PlayerData.petStar(id) < goal && guard-- > 0) {
        const cost = PlayerData.starUpCost(id);
        if (cost === null) break;
        const need = Math.max(0, cost - PlayerData.petShards(id));
        if (need > 0) PlayerData.addShards(id, need);
        if (!PlayerData.starUp(id)) break;
      }
      parts.push(`${name}${PlayerData.petStar(id)}★`);
    }
    return parts.length ? `编队 → ${parts.join(' / ')}` : '编队为空';
  }

  private _saveState(): void {
    try {
      Platform.setStorageSync(GM_STORAGE_KEY, JSON.stringify({
        enabled: this._enabled,
        comboProbe: this._comboProbe,
      }));
    } catch (_) { /* */ }
  }

  private _loadState(): void {
    if (!this._runtimeAllowed) {
      this._enabled = false;
      return;
    }
    try {
      const raw = Platform.getStorageSync(GM_STORAGE_KEY);
      if (raw) {
        const data = JSON.parse(raw);
        this._enabled = !!data.enabled;
        this._comboProbe = !!data.comboProbe;
      }
    } catch (_) { /* */ }
    if (!this._enabled) {
      this._enabled = true;
      this._saveState();
      console.log('[GM] 开发者工具环境，自动激活 GM');
    }
  }
}

export const GMManager = new GMManagerClass();
