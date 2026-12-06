/**
 * 章节地图节点布局 — 打包进游戏的默认坐标（真机生效）
 *
 * 运营统一：每章固定 8 关，全章共用本套 8 点路径（对齐当前 title_screen 石径）。
 */
import type { MapPoint } from './chapterMap';

export const CHAPTER_MAP_BUNDLED_BY_COUNT: Readonly<Record<number, readonly MapPoint[]>> = {
  8: [
    { x: 0.655, y: 0.746 },
    { x: 0.435, y: 0.706 },
    { x: 0.375, y: 0.642 },
    { x: 0.525, y: 0.556 },
    { x: 0.726, y: 0.492 },
    { x: 0.555, y: 0.418 },
    { x: 0.466, y: 0.342 },
    { x: 0.688, y: 0.258 },
  ],
};
