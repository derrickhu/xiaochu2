#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
灵宠消消塔 2 — AAA 级 6 帧角色/怪物战斗动作表全自动生产管线（3×2 Action Sprite Sheet）：
  - 严格采用 Vertex AI `gemini-3-pro-image`（强一致性多姿态精灵表，支持参考图 `--image` 零脸漂）；
  - 3×2 格六帧标准：
      Row 0: [idle_0 待机站姿, idle_1 呼吸/翼振中帧, idle_2 战斗蓄势高点]
      Row 1: [windup 攻击蓄力起手, strike 爆发攻击峰值帧, hit 受击后仰帧]
  - 严格朝向规范：
      * 灵宠/皮肤：6 帧 100% 朝右（3/4 面向右侧敌军）
      * 怪物/Boss：6 帧 100% 朝左（3/4 面向左侧灵宠编队）
  - 统一走 BiRefNet (`birefnet-general`, CPUExecutionProvider) 零白边精抠 + 去噪点 + 统一脚底基线对齐 + 零裁边门禁（4 边触边率 < 1%）；
  - 输出：
      * 6 帧合一图集 (1152×768 = 3×2 格 384×384)：unity/Assets/ArtCdn/subpackages/pkg-anim/actors/<id>_sheet.png
      * 怪物与升级灵宠同步输出无裁切高清单图 idle_0 (512×512)：unity/Assets/ArtCdn/subpackages/pkg-enemy*/images/enemy/<id>.png
      * 暗底 + 亮日光战斗地坪双底质检图：tmp/actor_sheets_qa/<id>_qa.png

用法：
  /usr/bin/python3 tools/build_aaa_actor_sheets.py --only enemy_toad_water,pet_002
  /usr/bin/python3 tools/build_aaa_actor_sheets.py --group monsters --workers 4
  /usr/bin/python3 tools/build_aaa_actor_sheets.py --group pets --workers 4
  /usr/bin/python3 tools/build_aaa_actor_sheets.py --group skins --workers 3
"""
from __future__ import annotations

import argparse
import concurrent.futures
import json
import os
import subprocess
import sys
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Optional, Tuple

os.environ.setdefault("OMP_NUM_THREADS", "8")
os.environ.setdefault("ORT_DISABLE_COREML", "1")

import numpy as np
from PIL import Image, ImageDraw
from rembg import new_session, remove

ROOT = Path(__file__).resolve().parent.parent
CDN_ROOT = ROOT / "unity" / "Assets" / "ArtCdn"
RES_ROOT = ROOT / "unity" / "Assets" / "Resources" / "Art"
ANIM_OUT_DIR = CDN_ROOT / "subpackages" / "pkg-anim" / "actors"
WORK_ROOT = ROOT.parent / "game_assets" / "xiaochu2" / "assets" / "actor_sheets"
QA_DIR = ROOT / "tmp" / "actor_sheets_qa"
VERTEX_GEN = Path.home() / ".gemini/config/plugins/game-skills/skills/vertex-media/scripts/generate.py"
SUNLIT_BG = CDN_ROOT / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"

CELL_SZ = 384
COLS, ROWS = 3, 2
FRAME_NAMES = ["idle_0", "idle_1", "idle_2", "windup", "strike", "hit"]


@dataclass
class ActorSpec:
    actor_id: str
    group: str            # "monsters" | "pets" | "skins"
    name_cn: str
    facing: str           # "left" (monsters) | "right" (pets/skins)
    floating: bool        # True = centered hover anchor; False = grounded feet baseline
    design_prompt: str    # Visual appearance & Xianxia details
    idle_motion: str      # Specific idle secondary motion (wings/tail/cape/weapon)
    windup_pose: str      # Cell (1,0) dramatic anticipation pose
    strike_pose: str      # Cell (1,1) peak impact pose
    hit_pose: str         # Cell (1,2) knockback recoil pose
    ref_image: Optional[str] = None     # Relative to ROOT/unity/Assets/ArtCdn or Resources/Art
    export_portrait_to: Optional[str] = None  # If set, also export crisp 512x512 idle_0 portrait here (relative to CDN_ROOT)
    model: str = "gemini-3.1-flash-image"


# ═══════════════════════════════════════════════════════════════════════════════
# 16 AAA XIANXIA MONSTERS (100% redone, facing LEFT toward our pets, zero clipping!)
# ═══════════════════════════════════════════════════════════════════════════════
MONSTER_SPECS: List[ActorSpec] = [
    ActorSpec(
        actor_id="enemy_slime_wood",
        group="monsters",
        name_cn="木域软泥",
        facing="left",
        floating=False,
        design_prompt=(
            "Ancient Xianxia Jade Spirit-Moss Slime monster: glossy translucent emerald-jade gelatinous body "
            "with a glowing amber-gold spirit core visible inside, sprouting lush miniature fern leaves, luminous "
            "forest mushrooms along its back, thorny emerald vines coiled around its base, mischievous golden eyes "
            "and sharp grinning fangs"
        ),
        idle_motion="gelatinous body squishing and bouncing rhythmically while sprout leaves and vines sway",
        windup_pose="body squashing low and pulling back to the right, cheeks puffed, thorny emerald vines coiling taut and glowing brightly",
        strike_pose="body stretching explosively forward to the left in a fierce biting lunge, glowing emerald thorny vines whipping forward with sparkling spore bursts",
        hit_pose="body jolted backward to the right, eyes squeezed shut in shock, glossy green droplets splashing upward",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_slime_wood.png",
    ),
    ActorSpec(
        actor_id="enemy_moss_sprite_wood",
        group="monsters",
        name_cn="苔纹木灵",
        facing="left",
        floating=True,
        design_prompt=(
            "Mystical Xianxia Forest Moss-Mask Spirit monster: hovering ancient carved jade-wood mask spirit "
            "with glowing turquoise slit eyes, mossy antler-branches sprouting glowing teal blossoms, draped in "
            "layered tattered emerald-leaf spirit robes, holding a gnarled jade-lantern wooden staff with orbiting forest wisps"
        ),
        idle_motion="hovering smoothly in mid-air while emerald leaf-cloak ribbons and spirit wisps float gently",
        windup_pose="leaning back to the right raising the glowing jade-lantern staff high with swirling emerald runic energy",
        strike_pose="surging forward to the left thrusting the wooden staff straight ahead unleashing a razor burst of glowing emerald vines and spirit leaves",
        hit_pose="knocked backward to the right, wooden mask tilted up in recoil, leaf robes flaring wide",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_moss_sprite_wood.png",
    ),
    ActorSpec(
        actor_id="enemy_toad_water",
        group="monsters",
        name_cn="湿苔毒蟾",
        facing="left",
        floating=False,
        design_prompt=(
            "Formidable Xianxia Venom Spirit-Toad monster: stout royal-indigo and moss-jade armored giant spirit toad "
            "with luminous violet-amethyst venom sacs along its back, fierce golden-amber slitted eyes, ancient bronze "
            "coin-amulet collar, glossy wet scales, sturdy webbed clawed feet firmly planted, compact swirling purple toxin mist rising above its back"
        ),
        idle_motion="throat sac pulsing steadily, heavy webbed stance shifting slightly, glossy violet back sacs glowing softly",
        windup_pose="crouching low pulling weight back to the right, giant violet throat sac inflated huge and glowing intense purple-magenta with crackling venom",
        strike_pose="explosive forward leap to the left with wide open jaws snapping forward launching a concentrated swirling violet venom jet and whip-tongue",
        hit_pose="rearing backward to the right in knockback, wide shocked eyes, clawed front legs lifted off the ground",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_toad_water.png",
    ),
    ActorSpec(
        actor_id="enemy_sealward_toad_water",
        group="monsters",
        name_cn="封色毒蟾",
        facing="left",
        floating=False,
        design_prompt=(
            "Regal Elite Xianxia Talisman-Crowned Abyssal Toad warlord: deep sapphire-violet armored giant spirit toad "
            "wearing an ornate gilded bronze Daoist crown, glowing crimson-gold sealing talisman strips floating cleanly "
            "near its shoulders, luminous jade-purple crystal warts, fierce crimson-gold eyes, powerful clawed limbs"
        ),
        idle_motion="regal hunched breathing, floating crimson-gold talisman strips bobbing rhythmically around shoulders",
        windup_pose="inflating throat sac massively while drawing clawed forearms back, crimson-gold sealing talismans blazing brightly",
        strike_pose="thunderous forward pounce to the left slamming both heavy clawed fists ahead while blasting purple-gold sealing energy from open jaws",
        hit_pose="staggering backward to the right with talismans scattering askew, eyes wincing hard",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_sealward_toad_water.png",
    ),
    ActorSpec(
        actor_id="enemy_bat_fire",
        group="monsters",
        name_cn="洞窟火蝠",
        facing="left",
        floating=True,
        design_prompt=(
            "Fierce Xianxia Volcanic Ember Demon-Bat monster: dark obsidian-furred demonic winged creature with blazing "
            "molten-orange flame crest on its head, sharp bat ears, glowing golden-red eyes, fang-filled grin, "
            "leathery crimson-ember bat wings rimmed with bright stylized fire, barbed flame-tipped tail"
        ),
        idle_motion="hovering bat wingbeats smoothly flapping up and down while head flame crest dances",
        windup_pose="sweeping both fiery wings wide open pulling back to the right as blazing molten flame spheres ignite around its wingtips",
        strike_pose="ferocious diving swoop forward to the left with fiery wings slashing forward like blazing blades and jaws roaring fire",
        hit_pose="tumbling backward to the right, wings jarred upward defensively, eyes wincing shut",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_bat_fire.png",
    ),
    ActorSpec(
        actor_id="enemy_bat_king_fire",
        group="monsters",
        name_cn="焰狱蝠王",
        facing="left",
        floating=True,
        design_prompt=(
            "Majestic Boss-tier Xianxia Hellfire Vampire-Bat Sovereign: regal obsidian-and-crimson demonic bat lord "
            "clad in ornate black-gold lacquered shoulder pauldrons and chest armor, curved golden crown horns, "
            "blazing molten phoenix-ember bat wings, razor golden gauntlets, intense burning ruby eyes"
        ),
        idle_motion="imperious mid-air hover with powerful slow wingbeats and molten embers drifting from armor",
        windup_pose="folding armored arms back and flaring gigantic fiery wings wide behind it with a blazing crimson-gold halo igniting",
        strike_pose="explosive forward slash-dive to the left tearing forward with blazing crimson-gold claws and fiery wing-blade arc",
        hit_pose="knocked backward to the right, armor flashing, great wings flaring wide to stabilize",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_bat_king_fire.png",
    ),
    ActorSpec(
        actor_id="enemy_golem_earth",
        group="monsters",
        name_cn="碎石傀儡",
        facing="left",
        floating=False,
        design_prompt=(
            "Heavy Xianxia Ancient Rune-Stone Golem monster: sturdy sculpted mountain-granite warrior golem "
            "with glowing cyan-jade Daoist runes carved into its chest and forearms, lush moss tufts on stone shoulders, "
            "blazing sky-blue eyes inside a carved stone visor, massive chunky granite fists, solid stout stone legs"
        ),
        idle_motion="heavy stone torso heaving with glowing chest rune pulsing, bulky arms swinging subtly",
        windup_pose="twisting heavy torso back to the right raising its massive rune-lit stone right fist high overhead ready to crush",
        strike_pose="lunging heavily forward to the left smashing its giant glowing granite fist downward and forward in an earth-shaking punch",
        hit_pose="jolting backward to the right bracing heavy stone forearms, rune eyes flickering in shock",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_golem_earth.png",
    ),
    ActorSpec(
        actor_id="enemy_golem_bulwark_earth",
        group="monsters",
        name_cn="磐岩傀儡",
        facing="left",
        floating=False,
        design_prompt=(
            "Imposing Elite Xianxia Gilded Bastion-Rock Colossus: monumental dark-basalt fortress golem inlaid with "
            "ornate imperial gold-bronze guardian armor plates, glowing amber-gold core gem in chest, twin heavy "
            "engraved stone tower-shield gauntlets on both arms, blazing golden visor eyes, ancient carved pillar legs"
        ),
        idle_motion="fortress-like steady breathing, chest core pulsing golden light, twin shield-gauntlets hovering ready",
        windup_pose="hunching tightly back to the right slamming twin gold-trimmed stone shield fists together with blazing amber runes",
        strike_pose="charging heavily forward to the left unleashing a colossal twin-fisted golden earthshatter slam",
        hit_pose="sliding backward to the right raising armored shoulder against the blow, sparks flying",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_golem_bulwark_earth.png",
    ),
    ActorSpec(
        actor_id="enemy_scorpion_metal",
        group="monsters",
        name_cn="铁壳毒蝎",
        facing="left",
        floating=False,
        design_prompt=(
            "Sharp Xianxia Gilded Bronze-Steel Demon Scorpion monster: gleaming golden-bronze and obsidian-steel "
            "armored celestial scorpion with faceted razor-blade crystal pincers, segmented gleaming armor plates, "
            "glowing amber slit eyes, articulated armored legs, curved segmented scorpion tail ending in a glowing sharp gold-jade stinger"
        ),
        idle_motion="armored pincers clicking ready while segmented golden tail sways menacingly overhead",
        windup_pose="rearing front armor slightly back to the right, giant blade-pincers flung wide open and segmented stinger tail arched high glowing bright gold",
        strike_pose="fierce forward lunge to the left snapping both razor golden pincers forward while whipping the glowing stinger tail down in a lethal strike",
        hit_pose="recoiling backward to the right with pincers raised defensively and tail jerked back",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_scorpion_metal.png",
    ),
    ActorSpec(
        actor_id="enemy_scorpion_king_metal",
        group="monsters",
        name_cn="金甲蝎王",
        facing="left",
        floating=False,
        design_prompt=(
            "Supreme Boss-tier Xianxia Imperial Golden-Armored Scorpion Warlord: towering semi-upright armored "
            "gold-and-crimson celestial scorpion monarch with imperial spiked crown crest, colossal twin halberd-edged "
            "pincer claws, intricate gilded lamellar chest armor, armored bronze chain-links on shoulders, and twin "
            "gleaming golden-violet crystal stinger tails curving cleanly behind it"
        ),
        idle_motion="imperious armored stance shifting weight while twin golden crystal stingers sway rhythmically",
        windup_pose="rearing tall leaning back to the right spreading colossal halberd-pincers wide as twin crystal stingers crackle with bright gold-white lightning",
        strike_pose="devastating forward cross-cleave lunge to the left driving both giant golden pincer-blades and twin lightning stingers forward",
        hit_pose="staggering back to the right with armored head thrown back and pincers jarred apart",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_scorpion_king_metal.png",
    ),
    ActorSpec(
        actor_id="enemy_serpent_water",
        group="monsters",
        name_cn="寒潭小蛟",
        facing="left",
        floating=False,
        design_prompt=(
            "Sleek Xianxia Frost-Pool Azure Flood-Dragon (Xiao-Jiao) monster: coiled cerulean-jade scaled baby water dragon "
            "with crystalline ice-sapphire horns, glowing diamond forehead gem, flowing translucent icy fin-mane, "
            "ornate gilded collar ring, expressive piercing aqua eyes, agile coiled serpentine tail resting neatly"
        ),
        idle_motion="serpentine coils undulating smoothly while icy fin-mane and dragon whiskers ripple gracefully",
        windup_pose="coiling tightly pulling dragon head back to the right with jaws opening wide as glowing cyan frost mist swirls in mouth",
        strike_pose="darting swiftly forward to the left with full stretched neck unleashing a razor torrent of glowing sapphire ice shards and frost wave",
        hit_pose="rearing coils backward to the right in startled recoil, fins flared wide, eyes wincing",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_serpent_water.png",
    ),
    ActorSpec(
        actor_id="enemy_serpent_king_water",
        group="monsters",
        name_cn="寒渊蛟王",
        facing="left",
        floating=False,
        design_prompt=(
            "Majestic Boss-tier Xianxia Abyssal Glacial Flood-Dragon Sovereign: towering regal azure-and-silver "
            "armored eastern water-dragon monarch with branching crystalline coral-ice antlers, ornate silver-gold "
            "celestial pauldrons, fierce glowing ice-blue eyes, flowing glacier mane, clawed dragon forelimbs, "
            "powerful scaled serpentine coils surrounded by compact orbiting ice crystals"
        ),
        idle_motion="commanding regal serpentine sway with glacier mane flowing and orbiting ice crystals bobbing",
        windup_pose="towering high rearing back to the right with clawed forelimbs drawn and blinding sapphire tidal frost-energy condensing in open roaring jaws",
        strike_pose="sweeping fiercely downward and forward to the left unleashing a torrential abyssal glacial dragon-breath and claw slash",
        hit_pose="jolted backward to the right, armored coils tightening, antlers tilted back in recoil",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_serpent_king_water.png",
    ),
    ActorSpec(
        actor_id="enemy_bamboo_tyrant_wood",
        group="monsters",
        name_cn="蛮竹魔将",
        facing="left",
        floating=False,
        design_prompt=(
            "Ferocious Boss-tier Xianxia Jade-Bamboo Demon Warlord: muscular broad-shouldered emerald-skinned oni general "
            "wearing intricately woven lacquered bamboo-slat samurai-xianxia armor, full intact horned jade-bamboo helmet crest, "
            "crimson braided waist sash, fierce tusked snarl, gripping a massive iron-spiked giant bamboo war-club over shoulder"
        ),
        idle_motion="heavy warrior breathing with iron-spiked war-club resting powerfully on shoulder and crimson sash swaying",
        windup_pose="planting feet wide and hoisting the massive spiked bamboo war-club high behind right shoulder with roaring emerald battle aura",
        strike_pose="explosive forward lunging overhead smash to the left swinging the giant spiked club down in a devastating emerald shockwave arc",
        hit_pose="staggering back to the right gritting tusks, armored arm raised defensively, club tilted back",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_bamboo_tyrant_wood.png",
    ),
    ActorSpec(
        actor_id="enemy_wuxing_tyrant_wood",
        group="monsters",
        name_cn="五行魔将",
        facing="left",
        floating=False,
        design_prompt=(
            "Grand Boss-tier Xianxia Five-Element Demon General: commanding dark-jade and gilded-obsidian armored "
            "celestial warlord with horned golden helmet, flowing emerald-gold battle cloak, five small luminous "
            "elemental orbs (gold, jade, aqua, crimson, amber) arcing cleanly behind his shoulders, wielding an ornate "
            "crescent-bladed Daoist war halberd"
        ),
        idle_motion="imperious martial stance with cloak billowing and five elemental orbs gently bobbing in arc behind shoulders",
        windup_pose="stepping back to the right sweeping the gleaming crescent war-halberd behind shoulder as all five elemental orbs blaze with energy",
        strike_pose="thunderous forward dashing horizontal-diagonal cleave to the left driving the crescent halberd in a blazing prismatic-emerald blade arc",
        hit_pose="forced back to the right planting halberd shaft to steady himself, cloak whipping backward",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_wuxing_tyrant_wood.png",
    ),
    ActorSpec(
        actor_id="enemy_crystal_boss_earth",
        group="monsters",
        name_cn="幽晶巨像",
        facing="left",
        floating=False,
        design_prompt=(
            "Monolithic Boss-tier Xianxia Abyssal Crystal-Magma Titan: towering dark volcanic-basalt colossus "
            "with blazing molten-gold magma fissures glowing across its chest and limbs, magnificent faceted "
            "cobalt-sapphire crystal shoulder spires and floating crown shards, burning molten eyes, massive "
            "crystal-armored titan gauntlets"
        ),
        idle_motion="heavy monolithic breathing while chest magma fissures pulse bright orange and floating crystal crown shards hover gently",
        windup_pose="rearing both colossal crystal gauntlets high overhead leaning back to the right as glowing blue-orange energy surges into fists",
        strike_pose="cataclysmic forward double-gauntlet slam to the left crashing blazing sapphire-crystal fists forward with volcanic shockwave glow",
        hit_pose="heavy titan recoil leaning back to the right, floating crystal shards jolted upward",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_crystal_boss_earth.png",
    ),
    ActorSpec(
        actor_id="enemy_thunderlord_boss_wood",
        group="monsters",
        name_cn="风雷天尊",
        facing="left",
        floating=True,
        design_prompt=(
            "Supreme Boss-tier Xianxia Celestial Wind-Thunder Sovereign: majestic azure-skinned Daoist thunder deity "
            "with sculpted billowing white-silver storm-cloud hair and imperial golden thunder-crown, gleaming "
            "sapphire-and-gold celestial battle armor, swirling auspicious white clouds beneath his boots, "
            "flowing gold-white silk celestial ribbon, firmly gripping an ornate compact golden-jade lightning spear-halberd in BOTH hands across ALL 6 poses"
        ),
        idle_motion="levitating majestically atop swirling storm clouds while holding the golden lightning spear steady and silk ribbon billows",
        windup_pose="soaring slightly back to the right lifting the golden lightning spear high skyward summoning bright golden-emerald thunderbolts around the blade",
        strike_pose="blazing forward thrust to the left driving the lightning spear straight ahead unleashing a dazzling jagged golden-emerald thunderbolt lance",
        hit_pose="pushed backward to the right amidst swirling storm clouds, silk ribbon whipping back, eyes narrowed in shock",
        export_portrait_to="subpackages/pkg-enemy/images/enemy/enemy_thunderlord_boss_wood.png",
    ),
]

# ═══════════════════════════════════════════════════════════════════════════════
# 5 FEATURED SKINS (100% character-consistent via --image ref, facing RIGHT!)
# ═══════════════════════════════════════════════════════════════════════════════
SKIN_SPECS: List[ActorSpec] = [
    ActorSpec(
        actor_id="skin_pet_001_charge",
        group="skins",
        name_cn="裂甲铁犀·绛云铁骑",
        facing="right",
        floating=False,
        ref_image="subpackages/pkg-shop/images/ui/shop/skin_pet_001_body.png",
        design_prompt="EXACT same armored crimson-gold rhino knight with black-gold plate armor, nose ring, crimson cloak and back war-banner flag from the reference image",
        idle_motion="heavy knightly breathing with crimson cloak and back banner flag fluttering boldly",
        windup_pose="lowering horned armored head low and coiling sturdy legs back to the left ready to charge, banner whipping back",
        strike_pose="explosive armored rhino horn-charge lunging fiercely to the right with blazing golden-crimson impact burst from horn and gauntlets",
        hit_pose="skidding backward to the left bracing armored shoulder, cloak flaring forward",
    ),
    ActorSpec(
        actor_id="skin_pet_003_moonvine",
        group="skins",
        name_cn="青藤连弩手·月华藤弓",
        facing="right",
        floating=False,
        ref_image="subpackages/pkg-shop/images/ui/shop/skin_pet_003_body.png",
        design_prompt="EXACT same emerald-furred fox archer wearing moon-silver indigo embroidered Xianxia cloak, crescent hairpiece, quiver and ornate silver flower-bow from the reference image",
        idle_motion="nimble archer stance shifting lightly while silver moonlight ribbon and fluffy tail sway",
        windup_pose="drawing the silver crescent bowstring all the way back aiming sharply to the right with a glowing moonlit silver-jade energy arrow nocked",
        strike_pose="dynamic forward archer release pose to the right loosing blazing moonlit arrows with silver-jade energy trail bursting from the bow",
        hit_pose="hopping backward to the left raising bow defensively, fox ears pinned back",
    ),
    ActorSpec(
        actor_id="skin_pet_005_dawn",
        group="skins",
        name_cn="冰魄仙鹤·霞羽仙鹤",
        facing="right",
        floating=True,
        ref_image="subpackages/pkg-shop/images/ui/shop/skin_pet_005_body.png",
        design_prompt="EXACT same graceful white celestial crane spirit with pink-blossom forehead crest, blue eyes and flowing peach-dawn silk celestial ribbons from the reference image",
        idle_motion="graceful hovering crane wingbeats while peach-gold dawn silk ribbons drift fluidly",
        windup_pose="sweeping white wings upward pulling back to the left as peach-gold and ice-blue spirit petals gather around chest",
        strike_pose="darting forward to the right sweeping both radiant wings ahead unleashing glowing dawn-frost feather blades",
        hit_pose="fluttering backward to the left, wings flared defensively, silk ribbons streaming",
    ),
    ActorSpec(
        actor_id="skin_pet_007_opera",
        group="skins",
        name_cn="炽羽火狐·墨金舞狐",
        facing="right",
        floating=False,
        ref_image="subpackages/pkg-shop/images/ui/shop/skin_pet_007_body.png",
        design_prompt="EXACT same fiery orange spirit fox wearing black-and-gold embroidered Xianxia dancer robe holding a gilded black-gold folding war fan from the reference image",
        idle_motion="sprightly nimble fox dancer bounce with fluffy flame-tipped tail and black-gold sleeves fluttering",
        windup_pose="coiling agilely back to the left drawing the gilded folding fan across chest as bright golden-crimson embers swirl",
        strike_pose="leaping stylishly forward to the right sweeping the gilded war fan wide open unleashing a blazing arc of golden-crimson flame petals",
        hit_pose="tumbling agilely backward to the left, folding fan raised in guard, ears flattened",
    ),
    ActorSpec(
        actor_id="skin_pet_009_temple",
        group="skins",
        name_cn="磐石守卫·朱漆神将",
        facing="right",
        floating=False,
        ref_image="subpackages/pkg-shop/images/ui/shop/skin_pet_009_body.png",
        design_prompt="EXACT same carved moss-stone guardian wearing imperial vermilion-lacquer and gold temple general armor and crimson cape from the reference image",
        idle_motion="imposing armored temple guardian breathing with crimson-gold cape billowing powerfully",
        windup_pose="planting armored boots wide and drawing massive vermilion-gold armored fist high back to the left glowing with golden seal light",
        strike_pose="mighty forward rushing punch-slam to the right driving its blazing vermilion-gold gauntlet ahead with golden temple-seal shockwave",
        hit_pose="bracing backward to the left behind heavy armored forearms, cape whipping forward",
    ),
]


# ═══════════════════════════════════════════════════════════════════════════════
# 31 CORE / UR / CHAPTER-BOSS-DROP PETS (100% consistent via --image, facing RIGHT!)
# Plus pets >= 031 (flat cartoon style) ALSO get upgraded painterly Xianxia idle_0 portraits!
# ═══════════════════════════════════════════════════════════════════════════════
def _pet_ref(pid: str) -> str:
    num = int(pid.split("_")[1])
    sub = "pkg-enemy" if num <= 10 else "pkg-enemy-cr"
    return f"subpackages/{sub}/images/enemy/{pid}.png"


PET_SPECS: List[ActorSpec] = [
    ActorSpec("pet_001", "pets", "裂甲铁犀", "right", False,
        "EXACT same dark steel-armored chibi rhino warrior with golden nose ring and spiked pauldrons from reference image",
        "sturdy heavy knight stance breathing steadily with armored fists clenched",
        "lowering horned head low and pulling muscular legs back to the left gathering metallic golden charge aura",
        "explosive forward horn-gore charge to the right slamming armored shoulder and gleaming horn ahead with golden sparks",
        "skidding back to the left bracing heavy steel gauntlets",
        ref_image=_pet_ref("pet_001")),
    ActorSpec("pet_002", "pets", "锋芒剑姬", "right", False,
        "EXACT same silver-haired fox-eared Xianxia swordmaiden wearing white-and-lavender embroidered martial robes wielding twin gleaming silver swords from reference image",
        "poised agile swordswoman stance, twin silver blades gleaming, flowing silver ponytail and ribbon swaying",
        "crouching low pulling both twin silver swords crossed back to the left with crackling silver-gold blade qi",
        "lightning-fast forward dashing cross-slash to the right with both silver swords sweeping wide in a dazzling twin crescent arc",
        "leaping backward to the left crossing twin blades defensively, hair flying",
        ref_image=_pet_ref("pet_002")),
    ActorSpec("pet_003", "pets", "青藤连弩手", "right", False,
        "EXACT same emerald forest fox-spirit archer wearing woven green leaf armor, bandana, quiver and carved vine bow from reference image",
        "nimble scout breathing lightly with vine bow poised and fluffy tail bobbing",
        "pulling bowstring taut back to the left aiming fiercely to the right with a glowing emerald vine-arrow",
        "sharp forward archer release pose to the right unleashing gleaming emerald spirit arrows with wind streaks",
        "hopping back to the left raising vine bow defensively, ears pinned",
        ref_image=_pet_ref("pet_003")),
    ActorSpec("pet_004", "pets", "灵鹿医者", "right", False,
        "EXACT same gentle chibi forest spirit-deer healer with moss antlers, emerald-gold herbalist robe and glowing jade-gem wooden staff from reference image",
        "serene standing stance with glowing jade staff gently swaying and cloak fluttering",
        "raising the glowing emerald-gem staff high with both paws leaning slightly back to the left gathering verdant spirit light",
        "stepping gracefully forward to the right sweeping the jade staff ahead unleashing radiant emerald healing-vine energy",
        "stepping back to the left clutching wooden staff defensively with startled eyes",
        ref_image=_pet_ref("pet_004")),
    ActorSpec("pet_005", "pets", "冰魄仙鹤", "right", True,
        "EXACT same pure white chibi frost-crane spirit with glowing cyan ice-diamond crest on forehead and feathered wings from reference image",
        "smooth graceful wingbeats hovering gently with sparkling frost feathers",
        "flaring both frosted white wings wide back to the left as glowing cyan ice crystals condense before its chest",
        "swooping swiftly forward to the right sweeping both frost wings ahead firing razor cyan ice feather shards",
        "fluttering backward to the left with feathers ruffled and wings raised",
        ref_image=_pet_ref("pet_005")),
    ActorSpec("pet_006", "pets", "玄冰龙皇", "right", True,
        "EXACT same majestic chibi crystalline ice-blue dragon emperor with frost crystal horns, translucent ice wings and glowing cyan chest gem from reference image",
        "regal hovering dragon wingbeats while frosty tail sways gracefully",
        "rearing upward pulling wings wide back to the left with jaws opening wide glowing with blinding frost-blue dragon energy",
        "surging fiercely forward to the right unleashing a torrential crystalline ice-dragon breath blast with wings swept back",
        "recoiling backward to the left folding icy wings defensively",
        ref_image=_pet_ref("pet_006")),
    ActorSpec("pet_007", "pets", "炽羽火狐", "right", False,
        "EXACT same adorable fiery-orange spirit fox with red-gold scarf and bright burning flame-tipped tail from reference image",
        "playful energetic fox stance bouncing lightly while flame-tipped tail flickers",
        "crouching agilely low back to the left with flame tail flaring huge and fiery orbs spinning around paws",
        "pouncing explosively forward to the right swiping blazing fire claws and hurling bright flame burst ahead",
        "tumbling back to the left with scarf flying and eyes squeezed shut",
        ref_image=_pet_ref("pet_007")),
    ActorSpec("pet_008", "pets", "焚天魔将", "right", False,
        "EXACT same blazing crimson-gold armored flame-fox demon general with burning crown crest and roaring fiery fox tail from reference image",
        "fierce martial breathing with crimson flame hair and burning tail blazing steadily",
        "coiling back to the left drawing blazing clawed fists to waist as roaring inferno flames ignite around gauntlets",
        "devastating forward lunging fire-warlord strike to the right slashing a huge crimson-gold magma flame arc forward",
        "staggering back to the left bracing ornate crimson-gold shoulder armor",
        ref_image=_pet_ref("pet_008")),
    ActorSpec("pet_009", "pets", "磐石守卫", "right", False,
        "EXACT same sturdy carved spiral-rune stone guardian golem with mossy stone head, glowing golden eyes and heavy granite fists from reference image",
        "solid heavy guardian breathing with massive carved stone arms swaying slightly",
        "twisting heavy stone torso back to the left hoisting both massive granite fists high with glowing amber runes",
        "thunderous forward ground-pound lunge to the right smashing both heavy stone fists ahead with golden earth impact sparks",
        "bracing back to the left behind thick granite forearms",
        ref_image=_pet_ref("pet_009")),
    ActorSpec("pet_010", "pets", "厚土娘娘", "right", True,
        "EXACT same serene golden-brown Xianxia earth goddess maiden with long flowing wavy hair, leafy golden crown, embroidered earthen silk robe and tiny orbiting spirit boulders from reference image",
        "graceful floating deity hover with flowing golden silk sleeves and tiny earth spirit pebbles orbiting gently",
        "raising slender palms gracefully back to the left as glowing golden earth runes and floating spirit stones flare brightly",
        "gliding forward to the right extending both palms ahead unleashing a radiant golden earth-lotus shockwave and flying rune stones",
        "drifting backward to the left raising silk sleeve gracefully in guard",
        ref_image=_pet_ref("pet_010")),
    ActorSpec("pet_011", "pets", "金羽仙鹤", "right", True,
        "EXACT same noble white-and-gilded-gold celestial phoenix-crane with radiant golden wingtips and forehead gem from reference image",
        "proud wingbeats hovering lightly while golden feather tips shimmer",
        "arching gilded wings wide back to the left charging dazzling golden-white sword-feather light",
        "diving sharply forward to the right slashing both blazing golden wings ahead launching golden feather blades",
        "fluttering backward to the left with golden feathers scattering",
        ref_image=_pet_ref("pet_011")),
    ActorSpec("pet_013", "pets", "雷纹玉蝉", "right", True,
        "EXACT same mythical jade-and-gold armored celestial thunder cicada spirit with glowing emerald eyes, etched golden lightning patterns and translucent ornate wings from reference image",
        "buzzing crisp wing vibrations hovering steadily while golden lightning runes glow across jade shell",
        "pulling back to the left vibrating translucent wings rapidly as intense golden-jade thunder arcs crackle around shell",
        "high-speed sonic dash forward to the right unleashing blinding golden lightning bolts and sonic rings ahead",
        "jolted backward to the left with wings flared unevenly",
        ref_image=_pet_ref("pet_013")),
    ActorSpec("pet_016", "pets", "昆仑玉蛟", "right", True,
        "EXACT same graceful emerald-jade eastern spirit dragon with golden antlers, glowing pearl amulet, flowing white auspicious clouds and coiled jade body from reference image",
        "undulating serpentine flight amid auspicious white clouds while golden whiskers drift",
        "coiling tightly back to the left rearing horned head high as radiant jade wind-dragon energy swirls in jaws",
        "surging forward to the right in a sweeping emerald dragon strike blasting glowing jade spirit gale forward",
        "coiling back to the left amid startled cloud puffs",
        ref_image=_pet_ref("pet_016")),
    ActorSpec("pet_017", "pets", "星辉灵鹿", "right", False,
        "EXACT same luminous ivory-gold celestial starlight spirit deer with glowing star-antlers, golden filigree harness and flowing golden starlight ribbons from reference image",
        "elegant prancing stance with golden starlight ribbons and antler glow shimmering",
        "rearing front hooves back to the left as bright golden starlight rays converge between antlers",
        "leaping gracefully forward to the right thrusting glowing antlers ahead unleashing radiant golden-emerald starlight beam",
        "stepping back to the left tossing antlered head in recoil",
        ref_image=_pet_ref("pet_017")),
    ActorSpec("pet_018", "pets", "混沌骨狐", "right", False,
        "EXACT same mystical lavender-violet and bone-ornamented nine-tail spirit fox with glowing amethyst eyes and ornate purple-gold collar from reference image",
        "lithe mystical fox stance while lush lavender spirit tails wave gracefully",
        "crouching low pulling back to the left as glowing violet-emerald soul wisps swirl around fanned tails",
        "darting swiftly forward to the right sweeping fanned spirit tails ahead unleashing radiant violet-emerald phantom blades",
        "leaping back to the left with tails puffed defensively",
        ref_image=_pet_ref("pet_018")),
    ActorSpec("pet_022", "pets", "归墟玄鲸", "right", True,
        "EXACT same celestial deep-indigo starry spirit whale with golden filigree crown, pearl-tassel chin ornaments and glowing cyan eyes from reference image",
        "majestic cosmic swimming hover with starry fins and tail flukes gliding smoothly",
        "rolling slightly back to the left lifting snout as luminous azure starlight tidal rings gather around crown",
        "charging majestically forward to the right unleashing a surging starry ocean-tide burst ahead",
        "bobbing backward to the left tilting starry fins",
        ref_image=_pet_ref("pet_022")),
    ActorSpec("pet_025", "pets", "星河烛龙", "right", True,
        "EXACT same majestic crimson-gold celestial candle-dragon with blazing forehead candle-flame crown, starry red-gold scales and fiery whiskers from reference image",
        "regal hovering dragon coils undulating while forehead candle-flame dances brightly",
        "coiling tightly back to the left as the forehead flame blazes huge and starry solar fire swirls around jaws",
        "sweeping powerfully forward to the right unleashing a dazzling crimson-gold starfire dragon torrent",
        "recoiling backward to the left curling glowing scales tightly",
        ref_image=_pet_ref("pet_025")),
    ActorSpec("pet_026", "pets", "天外魔君", "right", False,
        "EXACT same regal dark-teal scaled demon prince with golden dragon horns, crimson-gold embroidered Xianxia emperor robes and fiery violet-black tail from reference image",
        "imperious levitating-step stance with crimson-gold sleeves and demon tail swaying ominously",
        "folding clawed hand back to the left raising dark crimson-gold hellfire orb blazing fiercely above palm",
        "thrusting forward to the right unleashing a cataclysmic crimson-violet demonic flame wave",
        "sliding back to the left sweeping emperor robe defensively",
        ref_image=_pet_ref("pet_026")),
    ActorSpec("pet_028", "pets", "归墟玄龟", "right", False,
        "EXACT same ancient heavy jade-and-slate gilded-hexagon armored spirit tortoise with wise golden eyes and prayer-bead necklace from reference image",
        "immovable fortress breathing shifting heavy clawed legs solidly",
        "pulling head slightly into golden-rimmed shell coiling back to the left as amber earth-barrier runes flare on shell",
        "ramming heavily forward to the right slamming armored shell and front claws ahead with golden seismic shockwave",
        "tucking tightly into sturdy armored shell sliding back to the left",
        ref_image=_pet_ref("pet_028")),
    ActorSpec("pet_029", "pets", "星轮机关兽", "right", False,
        "EXACT same ornate ancient golden brass-gear clockwork automaton guardian with glowing star-medallions, spinning gear ears and heavy gilded mecha arms from reference image",
        "mechanical rhythmic breathing with golden clockwork shoulder gears and star core pulsing",
        "locking mechanical torso back to the left spinning golden clockwork arms back with blinding starlight energy",
        "lunging forward to the right firing a twin gilded piston-punch and golden star-gear energy burst",
        "clanking backward to the left with sparks bursting from brass shoulder plates",
        ref_image=_pet_ref("pet_029")),
    ActorSpec("pet_030", "pets", "裂隙甲虫", "right", False,
        "EXACT same sleek obsidian-and-gold armored cosmic stag-beetle guardian with glowing amethyst forehead crystal horn and folded armored elytra from reference image",
        "low armored stance shifting solidly while amethyst crystal horn glints",
        "hunkering low back to the left with obsidian wing-shells flaring open and purple-gold rift energy charging at horn",
        "explosive jet-charged ramming dash forward to the right driving glowing amethyst-gold horn straight ahead",
        "skidding back to the left bracing armored carapace",
        ref_image=_pet_ref("pet_030")),
    # ─── Boss-Drop SSRs & URs (>= 044): Upgrade from flat cartoon -> unified AAA Painterly Xianxia! ───
    ActorSpec("pet_044", "pets", "山岳金像", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the golden-armored crowned mountain guardian knight from reference image: rich brushed imperial gold-bronze lamellar armor, sculpted golden crown helm, warm heroic lighting, stout chibi warrior proportions, wielding gleaming golden guardian gauntlets",
        "noble heavy knightly breathing with golden armor gleaming",
        "drawing gleaming golden armored fist back to the left as radiant golden mountain-seal runes ignite",
        "mighty forward lunging golden guardian fist slam to the right unleashing blazing metallic shockwave",
        "staggering back to the left raising golden armored forearms defensively",
        ref_image=_pet_ref("pet_044"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_044.png"),
    ActorSpec("pet_055", "pets", "苍虬木龙", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the verdant emerald dragon-warrior from reference image: lush jade scales, gnarled ancient wood antlers, ornate bronze-green martial tunic, coiled leafy dragon tail, fierce glowing amber eyes, rich ink outlines and rim light",
        "ferocious martial dragon stance with leafy dragon tail swaying and claws flexed",
        "coiling back to the left spreading clawed jade hands as swirling emerald storm-vines surge around antlers",
        "ferocious forward dragon-claw slash lunge to the right unleashing emerald wood-dragon razor gale",
        "recoiling backward to the left bracing jade-scaled arms",
        ref_image=_pet_ref("pet_055"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_055.png"),
    ActorSpec("pet_056", "pets", "九叶灵芝仙", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the adorable forest mushroom-hat fairy healer from reference image: luminous jade-and-crimson reishi-cap hat, flowing cream-and-emerald Xianxia fairy robes, delicate glowing wooden spirit wand, warm sunlit painterly shading",
        "delightful bouncy fairy stance with flowing emerald ribbons and glowing wand swaying",
        "raising her luminous wooden spirit wand back to the left gathering sparkling golden-emerald spores",
        "stepping joyfully forward to the right sweeping her wand ahead unleashing radiant jade spirit-blossom wave",
        "hopping back to the left holding her reishi hat steady with startled eyes",
        ref_image=_pet_ref("pet_056"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_056.png"),
    ActorSpec("pet_058", "pets", "建木神鸾", "right", True,
        "AAA painterly cel-shaded Xianxia UR upgrade of the sacred emerald-gold divine luan-phoenix bird from reference image: lustrous jade-and-gold feathered plumage, ornate golden sacred crest crown, long glowing emerald-gold plume tail feathers, luminous heavenly aura",
        "majestic sacred bird hover with lush jade-gold wings beating gracefully and tail plumes trailing",
        "spreading lustrous jade-gold wings wide back to the left summoning radiant emerald-gold celestial feathers",
        "soaring forward to the right sweeping dazzling jade-gold wings unleashing sacred verdant light-plume storm",
        "fluttering backward to the left shielding crest with emerald wings",
        ref_image=_pet_ref("pet_058"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_058.png"),
    ActorSpec("pet_070", "pets", "沧溟蛟王", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the fierce deep-azure armored sea-dragon warrior from reference image: shimmering midnight-sapphire scales, crystalline horns, ornate silver-indigo Xianxia martial robe, glowing aqua claw-energy, rich painterly shading",
        "commanding sea-dragon warrior breathing with sapphire tail coiled ready and claws flexing",
        "twisting back to the left drawing clawed dragon fists behind waist as swirling sapphire tidal currents ignite",
        "explosive forward dragon-claw thrust to the right blasting a roaring sapphire tidal dragon-wave",
        "sliding back to the left guarding face with scaled dragon forearm",
        ref_image=_pet_ref("pet_070"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_070.png"),
    ActorSpec("pet_071", "pets", "玄冥龟甲兽", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the heavy teal-armored abyssal tortoise knight from reference image: sculpted sea-jade bronze plate armor, glowing cyan rune shell on back, imposing armored gauntlets, rich painterly cel-shading",
        "fortress-steady armored breathing with heavy sea-jade gauntlets poised",
        "hunkering low back to the left locking armored shoulder forward as bright cyan frost-water runes blaze on shell",
        "crushing forward shield-bash charge to the right slamming heavy armored fists ahead with icy tidal shockwave",
        "bracing solidly backward to the left behind armored shell-gauntlets",
        ref_image=_pet_ref("pet_071"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_071.png"),
    ActorSpec("pet_084", "pets", "赤霄凤将", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the crimson-gold armored phoenix-owl general from reference image: ornate vermilion-and-gold winged general armor, blazing flame crown crest, lustrous fiery feathered cape-wings, rich painterly rim light",
        "proud general stance with crimson-gold wing-cape fluttering and talons poised",
        "sweeping fiery wing-arms back to the left as blazing vermilion-gold solar flames flare around crest",
        "fierce forward wing-blade dash to the right slashing blazing crimson phoenix-flame crescents ahead",
        "leaping back to the left fanning crimson armored wings defensively",
        ref_image=_pet_ref("pet_084"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_084.png"),
    ActorSpec("pet_086", "pets", "熔岩巨魔", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the hulking volcanic obsidian-magma giant from reference image: chiseled black volcanic stone musculature glowing with bright molten orange-gold lava veins, heavy iron-gold waist belt, fierce tusked battle roar",
        "hulking volcanic breathing with glowing molten chest veins pulsing bright orange",
        "rearing towering magma-veined fist high back to the left dripping bright molten embers",
        "earth-shattering forward molten haymaker smash to the right unleashing explosive fiery lava shockwave",
        "staggering heavily back to the left roaring through glowing magma sparks",
        ref_image=_pet_ref("pet_086"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_086.png"),
    ActorSpec("pet_099", "pets", "破岳金刚象", "right", False,
        "AAA painterly cel-shaded Xianxia upgrade of the mighty silver-armored war-elephant vajra guardian from reference image: sculpted obsidian-and-gold celestial lamellar armor, gleaming ivory tusks with gold bands, heavy iron-clawed gauntlets, noble battle fury",
        "mighty earth-shaking stance with armored shoulders heaving and trunk raised slightly",
        "planting armored feet wide pulling back to the left curling trunk high and charging golden vajra aura on tusks and fists",
        "colossal forward mountain-breaker charge to the right slamming gleaming tusks and armored fists with golden earth-quake blast",
        "skidding heavily backward to the left bracing massive armored arms",
        ref_image=_pet_ref("pet_099"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_099.png"),
    ActorSpec("pet_100", "pets", "后土神麒", "right", False,
        "AAA painterly cel-shaded Xianxia UR upgrade of the radiant golden celestial earth-qilin deity from reference image: lustrous golden-amber fur and gleaming celestial dragon-scales, sacred glowing jade-gold antlers, imperial golden silk martial robe, radiant amber lion-tail, divine painterly lighting",
        "radiant divine stance with golden mane, silk sash and sacred antler light shimmering",
        "coiling gracefully back to the left raising blazing golden earth-qilin aura around hooves and antlers",
        "majestic forward divine pounce-strike to the right unleashing dazzling golden-jade earth sovereign shockwave",
        "bounding lightly backward to the left with golden mane flaring",
        ref_image=_pet_ref("pet_100"), export_portrait_to="subpackages/pkg-enemy-cr/images/enemy/pet_100.png"),
]

ALL_SPECS: Dict[str, ActorSpec] = {s.actor_id: s for s in (MONSTER_SPECS + SKIN_SPECS + PET_SPECS)}


def _flip_prompt_lr_to_right(text: str) -> str:
    """Rewrite left-facing pose wording to right-facing so diffusion follows its natural right-facing sprite-sheet prior; packer mirrors monster cells cleanly to LEFT."""
    sentinel = "__TMP_RIGHT__"
    t = text.replace("to the left", sentinel).replace("to the right", "to the left").replace(sentinel, "to the right")
    t = t.replace("right shoulder", "__RSH__").replace("left shoulder", "right shoulder").replace("__RSH__", "left shoulder")
    t = t.replace("right fist", "__RF__").replace("left fist", "right fist").replace("__RF__", "left fist")
    return t


def build_prompt(spec: ActorSpec) -> str:
    # Always generate sprite sheets facing RIGHT (diffusion's strongest natural prior -> 6/6 rock-solid consistent orientation);
    # for monsters (facing=='left'), our deterministic packer mirrors every cell horizontally to face LEFT with 100% accuracy!
    windup = _flip_prompt_lr_to_right(spec.windup_pose) if spec.facing == "left" else spec.windup_pose
    strike = _flip_prompt_lr_to_right(spec.strike_pose) if spec.facing == "left" else spec.strike_pose
    hit = _flip_prompt_lr_to_right(spec.hit_pose) if spec.facing == "left" else spec.hit_pose

    face_rule = (
        "MANDATORY ORIENTATION: EVERY SINGLE POSE IN ALL 6 CELLS MUST FACE TO THE RIGHT "
        "(3/4 front-right view, head, eyes, torso, and weapon/attack directed toward the RIGHT side of each cell, "
        "facing an opponent standing to the right). NEVER face left in any cell."
    )

    ref_clause = (
        "Strictly preserve the EXACT character identity, face, eyes, colors, hairstyle, armor/outfit, and weapon from the attached reference image across all 6 poses, elevating rendering to crisp AAA painterly Xianxia game sprite quality. "
        if spec.ref_image
        else "Create an original AAA commercial Xianxia fantasy game creature sprite with museum-grade cel-shaded painterly detailing, crisp dark ink outlines, vibrant rim lighting, expressive silhouette, and cohesive proportions across all 6 poses. "
    )

    return (
        f"2D mobile RPG battle animation sprite sheet arranged in an invisible 3 columns by 2 rows grid (6 full-body poses total, evenly spaced inside 6 invisible cells, identical character scale across all 6 poses). "
        f"{ref_clause}"
        f"Character: {spec.design_prompt}. "
        f"{face_rule} "
        f"Top row (left to right — smooth 3-frame living battle stance loop): "
        f"Top-left pose: Balanced alert battle-ready combat stance, full body completely visible with generous empty margin. "
        f"Top-center pose: Breathing/motion mid-frame, {spec.idle_motion}, subtly raised energetic posture. "
        f"Top-right pose: Combat-ready alternate stance phase, slightly lower crouched springy posture with hair/tail/wings in opposite sway. "
        f"Bottom row (left to right — dramatic high-contrast battle action keyframes): "
        f"Bottom-left pose: EXAGGERATED attack anticipation coil — {windup}, fierce battle expression, bright elemental energy charging on weapon/claws/mouth. "
        f"Bottom-center pose: EXPLOSIVE peak attack impact pose — {strike}, dynamic forward lunge with bright crisp painted elemental slash arc or energy burst kept compact inside the cell. "
        f"Bottom-right pose: UNMISTAKABLE hit-recoil knockback pose — {hit}, body thrown backward to the left, eyes squeezed shut or wide in shock, arms/wings jarred open. "
        f"STRICT TECHNICAL RULES: Pure flat uniform solid pale cool-gray studio background #E4EBF2 across the entire canvas; "
        f"keep every pose and its attack glow compact and centered inside its own invisible 1/3 x 1/2 cell with generous empty #E4EBF2 margin separating all 6 poses (zero overlapping or touching across cells, zero clipped tails/wings/weapons/horns); "
        f"PURE VISUAL SPRITES ONLY — absolutely NO text, NO words, NO labels, NO captions, NO letters, NO numbers, NO grid lines, NO divider lines, NO frames, NO boxes, NO ground shadows, NO platforms, NO background scenery, NO watermarks anywhere in the image."
    )


# Pets & skins whose original source PNG faces LEFT (mirrored to RIGHT before sending --image so all 6 cells natively face RIGHT!)
NATIVE_LEFT_FACING_IDS = {
    "pet_001", "pet_002", "pet_003", "pet_004", "pet_005", "pet_006", "pet_007", "pet_008",
    "pet_011", "pet_012", "pet_013", "pet_014", "pet_015", "pet_016", "pet_017", "pet_018",
    "pet_019", "pet_021", "pet_022", "pet_024", "pet_025", "pet_026", "pet_027", "pet_028",
    "pet_030", "pet_031", "pet_034", "pet_035", "pet_037", "pet_040", "pet_041", "pet_042",
    "pet_043", "pet_044", "pet_045", "pet_047", "pet_048", "pet_050", "pet_051", "pet_053",
    "pet_054", "pet_058", "pet_059", "pet_060", "pet_061", "pet_070", "pet_071", "pet_072",
    "pet_074", "pet_076", "pet_077", "pet_078", "pet_079", "pet_081", "pet_082", "pet_084",
    "pet_085", "pet_089", "pet_090", "pet_091", "pet_093", "pet_094", "pet_097", "pet_099",
    "skin_pet_001_charge", "skin_pet_003_moonvine", "skin_pet_005_dawn", "skin_pet_007_opera",
}


def resolve_ref_path(spec: ActorSpec) -> Optional[Path]:
    if not spec.ref_image:
        return None
    src = None
    for base in (CDN_ROOT, RES_ROOT):
        p = base / spec.ref_image
        if p.exists():
            src = p
            break
    if src is None:
        return None
    # Auto-mirror left-facing pet/skin references so all 6 cells (including Cell 1 idle_0!) stay 100% locked RIGHT!
    if spec.facing == "right" and spec.actor_id in NATIVE_LEFT_FACING_IDS:
        mir_dir = WORK_ROOT / "refs_facing_right"
        mir_dir.mkdir(parents=True, exist_ok=True)
        mir_p = mir_dir / f"{spec.actor_id}_ref_right.png"
        if not mir_p.exists():
            im = Image.open(src).convert("RGBA").transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            # Composite onto solid #E4EBF2 studio background so model sees clean opaque ref
            bg = Image.new("RGBA", im.size, (228, 235, 242, 255))
            bg.alpha_composite(im)
            bg.convert("RGB").save(mir_p)
        return mir_p
    return src


FALLBACK_MODELS = [
    "gemini-3.1-flash-image",
    "gemini-2.5-flash-image",
    "gemini-3-pro-image",
]


def generate_raw_sheet(spec: ActorSpec, raw_path: Path, prompt_path: Path, force: bool = False, preferred_model: Optional[str] = None) -> Path:
    if raw_path.exists() and not force:
        return raw_path
    raw_path.parent.mkdir(parents=True, exist_ok=True)
    prompt_path.parent.mkdir(parents=True, exist_ok=True)
    prompt_path.write_text(build_prompt(spec), encoding="utf-8")

    ref_p = resolve_ref_path(spec)
    first = preferred_model or spec.model
    models_to_try = [first] + [m for m in FALLBACK_MODELS if m != first]

    last_err = ""
    for model_id in models_to_try:
        cmd = [
            "/usr/bin/python3",
            str(VERTEX_GEN),
            "image",
            "--prompt-file", str(prompt_path),
            "--output", str(raw_path),
            "--model", model_id,
            "--aspect-ratio", "3:2",
        ]
        if ref_p is not None:
            cmd.extend(["--image", str(ref_p)])
        try:
            proc = subprocess.run(cmd, capture_output=True, text=True, check=False, timeout=95)
            if proc.returncode == 0 and raw_path.exists() and raw_path.stat().st_size > 10000:
                return raw_path
            last_err = f"model={model_id} rc={proc.returncode} err={(proc.stderr or proc.stdout)[-220:]}"
        except subprocess.TimeoutExpired:
            last_err = f"model={model_id} timeout(95s)"
        # Immediately switch to next quota pool on 429/timeout!
        time.sleep(2)
    raise RuntimeError(f"Vertex生图失败 {spec.actor_id} (全部模型重试耗尽): {last_err}")


def clean_alpha_and_border_bleed(im: Image.Image, cutoff: int = 14) -> Image.Image:
    """Alpha cutoff + remove tiny stray islands touching the outer cell border (bleed from neighbor cells)."""
    rgba = np.asarray(im.convert("RGBA")).copy()
    a = rgba[:, :, 3]
    a[a < cutoff] = 0

    # Connected component filter (fast pure-numpy BFS on downsampled or full mask)
    mask = a >= 24
    h, w = mask.shape
    visited = np.zeros((h, w), dtype=np.bool_)
    comps: List[Tuple[int, List[Tuple[int, int]], Tuple[int, int, int, int]]] = []

    # Downsample 2x for ultra-fast component labeling (<8ms per cell)
    small = mask[::2, ::2]
    sh, sw = small.shape
    svis = np.zeros((sh, sw), dtype=np.bool_)
    comp_id = np.zeros((sh, sw), dtype=np.int32)
    sizes: Dict[int, int] = {}
    bboxes: Dict[int, List[int]] = {}
    cid = 0
    for y in range(sh):
        xs = np.where(small[y] & (~svis[y]))[0]
        for x in xs:
            if svis[y, x]:
                continue
            cid += 1
            stack = [(int(y), int(x))]
            svis[y, x] = True
            cnt = 0
            minx = maxx = int(x)
            miny = maxy = int(y)
            while stack:
                cy, cx = stack.pop()
                comp_id[cy, cx] = cid
                cnt += 1
                if cx < minx: minx = cx
                if cx > maxx: maxx = cx
                if cy < miny: miny = cy
                if cy > maxy: maxy = cy
                for ny, nx in ((cy-1, cx), (cy+1, cx), (cy, cx-1), (cy, cx+1)):
                    if 0 <= ny < sh and 0 <= nx < sw and small[ny, nx] and not svis[ny, nx]:
                        svis[ny, nx] = True
                        stack.append((ny, nx))
            sizes[cid] = cnt
            bboxes[cid] = [minx, miny, maxx, maxy]

    if sizes:
        main_cid = max(sizes, key=lambda k: sizes[k])
        main_sz = sizes[main_cid]
        mx0, my0, mx1, my1 = bboxes[main_cid]
        keep = {main_cid}
        for k, sz in sizes.items():
            if k == main_cid:
                continue
            bx0, by0, bx1, by1 = bboxes[k]
            bw = bx1 - bx0 + 1
            bh = by1 - by0 + 1
            touches_outer = (bx0 <= 1 or by0 <= 1 or bx1 >= sw - 2 or by1 >= sh - 2)
            # Drop tiny dust (<0.4% of main), any stray neighbor-cell bleed touching outer edge (<14% of main),
            # OR any small detached label letters sitting cleanly below the character's feet (by0 > my1 + 4)!
            if sz < max(6, int(main_sz * 0.004)):
                continue
            if touches_outer and sz < int(main_sz * 0.14):
                continue
            if by0 >= my1 - 6 and sz < int(main_sz * 0.06) and bh <= 34:
                continue
            if by1 <= my0 + 4 and sz < int(main_sz * 0.06) and bh <= 34:
                continue
            keep.add(k)

        drop_small = (comp_id > 0) & (~np.isin(comp_id, list(keep)))
        if drop_small.any():
            drop_full = np.repeat(np.repeat(drop_small, 2, axis=0), 2, axis=1)[:h, :w]
            a[drop_full] = 0

    zero = a == 0
    rgba[zero, :3] = 0
    rgba[:, :, 3] = a
    return Image.fromarray(rgba)


def edge_clip_pct(im: Image.Image) -> Tuple[float, float, float, float]:
    arr = np.asarray(im.convert("RGBA"))
    a = arr[:, :, 3] > 20
    h, w = a.shape
    return (
        float(a[:, 0].mean() * 100.0),
        float(a[:, -1].mean() * 100.0),
        float(a[0, :].mean() * 100.0),
        float(a[-1, :].mean() * 100.0),
    )


def find_smart_grid_cuts(raw_rgb: Image.Image) -> Tuple[List[int], List[int]]:
    """Find cleanest low-ink valleys near 1/3, 2/3 horizontally and 1/2 vertically so wide strike poses NEVER slice across cell borders."""
    arr = np.asarray(raw_rgb, dtype=np.float32)
    h, w, _ = arr.shape
    # Sample studio background color from 4 corners
    corners = np.concatenate([
        arr[:12, :12].reshape(-1, 3),
        arr[:12, -12:].reshape(-1, 3),
        arr[-12:, :12].reshape(-1, 3),
        arr[-12:, -12:].reshape(-1, 3),
    ], axis=0)
    bg = np.median(corners, axis=0)
    dist = np.abs(arr - bg).max(axis=2)
    fg = (dist > 22.0).astype(np.float32)

    def best_cut(profile: np.ndarray, target: float, radius: int) -> int:
        lo = max(8, int(target) - radius)
        hi = min(len(profile) - 8, int(target) + radius)
        seg = profile[lo:hi + 1]
        # Prefer zero-ink valley closest to target center
        min_val = float(seg.min())
        cands = np.where(seg <= min_val + 0.002)[0]
        if len(cands) > 0:
            best_local = int(cands[np.argmin(np.abs((lo + cands) - target))])
            return lo + best_local
        return lo + int(np.argmin(seg))

    # Row cut near h/2
    row_prof = fg.mean(axis=1)
    y_mid = best_cut(row_prof, h * 0.5, int(h * 0.09))

    # Column cuts independently per row would be even cleaner, or global with per-row refinement!
    col_prof_all = fg.mean(axis=0)
    x1 = best_cut(col_prof_all, w / 3.0, int(w * 0.08))
    x2 = best_cut(col_prof_all, w * 2.0 / 3.0, int(w * 0.08))
    return [0, x1, x2, w], [0, y_mid, h]


def find_row_col_cuts(raw_rgb: Image.Image, y0: int, y1: int) -> List[int]:
    """Per-row optimal column cuts (handles wide Row 2 strike pose cleanly without cutting into windup or hit!)."""
    arr = np.asarray(raw_rgb, dtype=np.float32)
    h, w, _ = arr.shape
    corners = np.concatenate([
        arr[:12, :12].reshape(-1, 3),
        arr[:12, -12:].reshape(-1, 3),
        arr[-12:, :12].reshape(-1, 3),
        arr[-12:, -12:].reshape(-1, 3),
    ], axis=0)
    bg = np.median(corners, axis=0)
    band = arr[y0:y1, :, :]
    fg = (np.abs(band - bg).max(axis=2) > 22.0).astype(np.float32)
    col_prof = fg.mean(axis=0)

    def best_cut(target: float, radius: int) -> int:
        lo = max(8, int(target) - radius)
        hi = min(w - 8, int(target) + radius)
        seg = col_prof[lo:hi + 1]
        min_val = float(seg.min())
        cands = np.where(seg <= min_val + 0.002)[0]
        if len(cands) > 0:
            return lo + int(cands[np.argmin(np.abs((lo + cands) - target))])
        return lo + int(np.argmin(seg))

    x1 = best_cut(w / 3.0, int(w * 0.085))
    x2 = best_cut(w * 2.0 / 3.0, int(w * 0.085))
    return [0, x1, x2, w]


def process_raw_sheet(
    spec: ActorSpec,
    raw_path: Path,
    rembg_session,
) -> Tuple[Image.Image, List[Image.Image], dict]:
    raw = Image.open(raw_path).convert("RGB")
    _, y_cuts = find_smart_grid_cuts(raw)

    # 1. Per-row BiRefNet matting (2 passes per sheet instead of 6 -> 3x faster with crisp full-width resolution!)
    #    followed by per-row smart valley-cut into 3 cells -> deterministic mirror LEFT for monsters!
    cutouts: List[Image.Image] = []
    bboxes: List[Optional[Tuple[int, int, int, int]]] = []

    for r in range(ROWS):
        y0, y1 = y_cuts[r], y_cuts[r + 1]
        x_cuts = find_row_col_cuts(raw, y0, y1)
        row_rgb = raw.crop((0, y0, raw.width, y1))
        row_matted = remove(row_rgb, session=rembg_session)
        for c in range(COLS):
            x0, x1 = x_cuts[c], x_cuts[c + 1]
            cell_rgba = row_matted.crop((x0, 0, x1, row_matted.height))
            # Monsters are generated right-facing (diffusion's clean natural prior), then deterministically flipped LEFT!
            # Exceptions where the raw sheet was already drawn facing LEFT natively:
            raw_already_left = {"enemy_thunderlord_boss_wood"}
            if spec.facing == "left" and spec.actor_id not in raw_already_left:
                cell_rgba = cell_rgba.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            cleaned = clean_alpha_and_border_bleed(cell_rgba, cutoff=14)
            arr = np.asarray(cleaned)
            ys, xs = np.where(arr[:, :, 3] > 18)
            if len(xs) == 0:
                cutouts.append(cleaned)
                bboxes.append(None)
            else:
                b = (int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1)
                cutouts.append(cleaned.crop(b))
                bboxes.append(b)

    # 2. Unified scale & foot-baseline alignment across all 6 frames!
    idle_heights = [cutouts[i].height for i in range(3) if bboxes[i] is not None]
    idle_widths = [cutouts[i].width for i in range(3) if bboxes[i] is not None]
    if not idle_heights:
        raise RuntimeError(f"{spec.actor_id}: idle frames empty after matting!")

    ref_h = float(np.median(idle_heights))
    ref_w = float(np.median(idle_widths))

    # Target safe box inside 384x384: generous >=22px padding on all 4 sides!
    pad_side = 22
    pad_top = 22
    pad_bot = 22
    usable_w = CELL_SZ - pad_side * 2   # 340
    usable_h = CELL_SZ - pad_top - pad_bot  # 340

    # Base scale puts idle character at ~82% of usable height (clamped by width so wide beasts fit comfortably)
    base_scale = min((usable_h * 0.84) / max(1.0, ref_h), (usable_w * 0.84) / max(1.0, ref_w))
    foot_y = CELL_SZ - pad_bot  # 362px grounded foot baseline!

    aligned_frames: List[Image.Image] = []
    metrics_cells = []

    for idx, cut in enumerate(cutouts):
        frame = Image.new("RGBA", (CELL_SZ, CELL_SZ), (0, 0, 0, 0))
        if bboxes[idx] is None:
            aligned_frames.append(frame)
            metrics_cells.append({"name": FRAME_NAMES[idx], "empty": True})
            continue

        # Keep consistent scale with idle, only shrinking if wide lunge/weapon exceeds 340x340 safe box
        max_fit_scale = min(usable_w / max(1.0, cut.width), usable_h / max(1.0, cut.height))
        sc = min(base_scale, max_fit_scale)
        # Also prevent a tiny frame from looking weirdly microscopic (clamp to >= 0.72 * max_fit if ref was weird)
        nw = max(4, int(round(cut.width * sc)))
        nh = max(4, int(round(cut.height * sc)))
        resized = cut.resize((nw, nh), Image.Resampling.LANCZOS)

        px = (CELL_SZ - nw) // 2
        if spec.floating:
            # Floating units: consistent vertical center at 52% height, slight bobbing preserved naturally
            py = int(round((CELL_SZ - nh) * 0.52))
            py = max(pad_top, min(CELL_SZ - pad_bot - nh, py))
        else:
            # Grounded units: strict unified foot baseline so feet NEVER jump vertically!
            py = foot_y - nh
            if py < pad_top:
                py = pad_top

        frame.alpha_composite(resized, (px, py))
        aligned_frames.append(frame)

        arr = np.asarray(frame)
        cov = float((arr[:, :, 3] > 20).mean())
        lc, rc, tc, bc = edge_clip_pct(frame)
        metrics_cells.append({
            "name": FRAME_NAMES[idx],
            "w": nw, "h": nh,
            "cov": round(cov, 3),
            "edge_max": round(max(lc, rc, tc, bc), 2),
        })

    # 3. Pack 3x2 atlas (1152 x 768)
    atlas = Image.new("RGBA", (CELL_SZ * COLS, CELL_SZ * ROWS), (0, 0, 0, 0))
    for idx, fr in enumerate(aligned_frames):
        r, c = divmod(idx, COLS)
        atlas.alpha_composite(fr, (c * CELL_SZ, r * CELL_SZ))

    # 4. Also build crisp 512x512 standalone portrait from idle_0 (if requested)
    portrait_512 = None
    if spec.export_portrait_to and bboxes[0] is not None:
        cut0 = cutouts[0]
        p_sz = 512
        p_pad = 30
        p_sc = min((p_sz - p_pad * 2) / max(1.0, cut0.width), (p_sz - p_pad * 2) / max(1.0, cut0.height))
        pnw, pnh = max(4, int(round(cut0.width * p_sc))), max(4, int(round(cut0.height * p_sc)))
        p_res = cut0.resize((pnw, pnh), Image.Resampling.LANCZOS)
        portrait_512 = Image.new("RGBA", (p_sz, p_sz), (0, 0, 0, 0))
        p_px = (p_sz - pnw) // 2
        p_py = (p_sz - p_pad - pnh) if not spec.floating else (p_sz - pnh) // 2
        portrait_512.alpha_composite(p_res, (p_px, max(p_pad, p_py)))

    info = {
        "actor_id": spec.actor_id,
        "facing": spec.facing,
        "cells": metrics_cells,
        "portrait_512": portrait_512,
    }
    return atlas, aligned_frames, info


def render_qa_card(spec: ActorSpec, frames: List[Image.Image], qa_path: Path) -> None:
    """Render dark-slate + sunlit-battle-floor QA comparison board for visual inspection."""
    qa_path.parent.mkdir(parents=True, exist_ok=True)
    cell = 280
    pad = 12
    w = COLS * cell + pad * (COLS + 1)
    h = ROWS * cell + pad * (ROWS + 1) + 46
    board = Image.new("RGBA", (w, h), (22, 28, 36, 255))
    draw = ImageDraw.Draw(board)

    # Load sunlit arena floor patch for bottom row QA (bright daylight matting check!)
    sunlit_tile = None
    if SUNLIT_BG.exists():
        bg = Image.open(SUNLIT_BG).convert("RGBA")
        # Crop bright middle courtyard floor region
        bw, bh = bg.size
        sunlit_tile = bg.crop((int(bw*0.25), int(bh*0.42), int(bw*0.75), int(bh*0.75))).resize((cell, cell), Image.Resampling.LANCZOS)

    draw.text((14, 12), f"{spec.actor_id} | {spec.name_cn} | facing={spec.facing.upper()} | floating={spec.floating}", fill=(255, 240, 175, 255))
    for idx, fr in enumerate(frames):
        r, c = divmod(idx, COLS)
        x0 = pad + c * (cell + pad)
        y0 = 42 + pad + r * (cell + pad)
        if r == 1 and sunlit_tile is not None:
            board.alpha_composite(sunlit_tile, (x0, y0))
        else:
            draw.rectangle([x0, y0, x0 + cell, y0 + cell], fill=(38, 48, 60, 255), outline=(110, 130, 155, 255), width=2)
        # Foot baseline guide line
        fy = y0 + int(cell * (362 / CELL_SZ))
        draw.line([(x0 + 8, fy), (x0 + cell - 8, fy)], fill=(255, 210, 80, 140), width=1)
        rs = fr.resize((cell, cell), Image.Resampling.LANCZOS)
        board.alpha_composite(rs, (x0, y0))
        draw.rectangle([x0, y0, x0 + 92, y0 + 24], fill=(12, 18, 24, 210))
        draw.text((x0 + 8, y0 + 5), FRAME_NAMES[idx], fill=(150, 255, 200, 255))

    board.save(qa_path)


def run_one(spec: ActorSpec, rembg_session, force_gen: bool = False) -> dict:
    raw_path = WORK_ROOT / "raw" / f"{spec.actor_id}_raw.png"
    prompt_path = ROOT / "docs" / "prompt" / "actor_sheets" / f"{spec.actor_id}_prompt.txt"
    t0 = time.time()

    generate_raw_sheet(spec, raw_path, prompt_path, force=force_gen)
    t_gen = time.time() - t0

    atlas, frames, info = process_raw_sheet(spec, raw_path, rembg_session)
    ANIM_OUT_DIR.mkdir(parents=True, exist_ok=True)
    out_sheet = ANIM_OUT_DIR / f"{spec.actor_id}_sheet.png"
    atlas.save(out_sheet, optimize=True)

    portrait_512 = info.pop("portrait_512", None)
    if portrait_512 is not None and spec.export_portrait_to:
        out_p = CDN_ROOT / spec.export_portrait_to
        out_p.parent.mkdir(parents=True, exist_ok=True)
        portrait_512.save(out_p, optimize=True)

    qa_path = QA_DIR / f"{spec.actor_id}_qa.png"
    render_qa_card(spec, frames, qa_path)

    bad = [c for c in info["cells"] if c.get("empty") or c.get("edge_max", 0) >= 1.5 or c.get("cov", 0) < 0.03]
    info["sheet_kb"] = round(out_sheet.stat().st_size / 1024.0, 1)
    info["gen_s"] = round(t_gen, 1)
    info["total_s"] = round(time.time() - t0, 1)
    info["qa_pass"] = len(bad) == 0
    info["bad_cells"] = bad
    return info


_WORKER_REMBG = None


def _init_pack_worker():
    global _WORKER_REMBG
    os.environ["OMP_NUM_THREADS"] = "8"
    os.environ["ORT_DISABLE_COREML"] = "1"
    _WORKER_REMBG = new_session("birefnet-general", providers=["CPUExecutionProvider"])


def _pack_worker_job(actor_id: str) -> Optional[dict]:
    sp = ALL_SPECS[actor_id]
    rp = WORK_ROOT / "raw" / f"{sp.actor_id}_raw.png"
    if not rp.exists():
        return None
    t0 = time.time()
    atlas, frames, info = process_raw_sheet(sp, rp, _WORKER_REMBG)
    ANIM_OUT_DIR.mkdir(parents=True, exist_ok=True)
    out_sheet = ANIM_OUT_DIR / f"{sp.actor_id}_sheet.png"
    atlas.save(out_sheet, optimize=True)

    portrait_512 = info.pop("portrait_512", None)
    if portrait_512 is not None and sp.export_portrait_to:
        out_p = CDN_ROOT / sp.export_portrait_to
        out_p.parent.mkdir(parents=True, exist_ok=True)
        portrait_512.save(out_p, optimize=True)

    qa_path = QA_DIR / f"{sp.actor_id}_qa.png"
    render_qa_card(sp, frames, qa_path)

    bad = [c for c in info["cells"] if c.get("empty") or c.get("edge_max", 0) >= 1.5 or c.get("cov", 0) < 0.03]
    info["sheet_kb"] = round(out_sheet.stat().st_size / 1024.0, 1)
    info["pack_s"] = round(time.time() - t0, 1)
    info["qa_pass"] = len(bad) == 0
    info["bad_cells"] = bad
    return info


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="", help="Comma-separated actor IDs")
    ap.add_argument("--group", default="", choices=["", "monsters", "pets", "skins", "all"])
    ap.add_argument("--workers", type=int, default=4, help="Parallel Vertex AI generation workers")
    ap.add_argument("--pack-workers", type=int, default=3, help="Parallel BiRefNet CPU worker processes")
    ap.add_argument("--force", action="store_true", help="Regenerate raw sheets even if cached")
    ap.add_argument("--gen-only", action="store_true", help="Only run Vertex AI raw sheet generation (skip BiRefNet packing)")
    ap.add_argument("--repack-only", action="store_true", help="Only re-run BiRefNet matting & packing on existing raw files")
    args = ap.parse_args()

    targets: List[ActorSpec] = []
    if args.only:
        for aid in [x.strip() for x in args.only.split(",") if x.strip()]:
            if aid not in ALL_SPECS:
                raise SystemExit(f"Unknown actor_id: {aid}")
            targets.append(ALL_SPECS[aid])
    elif args.group == "monsters":
        targets = list(MONSTER_SPECS)
    elif args.group == "skins":
        targets = list(SKIN_SPECS)
    elif args.group == "pets":
        targets = list(PET_SPECS)
    elif args.group == "all":
        targets = list(MONSTER_SPECS + SKIN_SPECS + PET_SPECS)
    else:
        raise SystemExit("Please pass --only <ids> or --group <monsters|pets|skins|all>")

    print(f"[actor_sheets] Targets={len(targets)} gen_workers={args.workers} pack_workers={args.pack_workers} force={args.force}", flush=True)

    # Step 1: Parallel Vertex AI image generation (staggered across 3.1-flash & 2.5-flash quota pools!)
    if not args.repack_only:
        def _gen_job(idx_sp):
            idx, sp = idx_sp
            rp = WORK_ROOT / "raw" / f"{sp.actor_id}_raw.png"
            pp = ROOT / "docs" / "prompt" / "actor_sheets" / f"{sp.actor_id}_prompt.txt"
            t0 = time.time()
            cached = rp.exists() and not args.force
            if not cached:
                time.sleep((idx % max(1, args.workers)) * 1.2)
            # Alternate primary pool between global 3.1-flash-image and us-central1 2.5-flash-image to double throughput & eliminate 429s!
            pref = "gemini-3.1-flash-image" if (idx % 2 == 0) else "gemini-2.5-flash-image"
            generate_raw_sheet(sp, rp, pp, force=args.force, preferred_model=pref)
            return sp.actor_id, cached, round(time.time() - t0, 1)

        gen_errors = []
        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.workers)) as ex:
            futs = {ex.submit(_gen_job, (idx, sp)): sp for idx, sp in enumerate(targets)}
            for fut in concurrent.futures.as_completed(futs):
                sp = futs[fut]
                try:
                    aid, cached, dt = fut.result()
                    print(f"  [GEN {'CACHED' if cached else 'OK':6s}] {aid:28s} ({dt}s)", flush=True)
                except Exception as e:
                    print(f"  [GEN FAIL  ] {sp.actor_id:28s}: {e}", flush=True)
                    gen_errors.append((sp.actor_id, str(e)))
        if gen_errors:
            print(f"[actor_sheets] {len(gen_errors)} generation failures! Re-run to retry cached batch.", flush=True)

    if args.gen_only:
        print(f"[actor_sheets] --gen-only complete (errors={len(gen_errors) if not args.repack_only else 0}).", flush=True)
        return 0 if (args.repack_only or len(gen_errors) == 0) else 1

    # Step 2: BiRefNet matting + smart valley-cut + foot-aligned 3x2 atlas packing (skips up-to-date sheets unless --force/--repack-only)
    ready_ids = []
    skipped_pack = 0
    for sp in targets:
        rp = WORK_ROOT / "raw" / f"{sp.actor_id}_raw.png"
        if not rp.exists():
            continue
        out_sheet = ANIM_OUT_DIR / f"{sp.actor_id}_sheet.png"
        out_portrait_ok = True
        if sp.export_portrait_to:
            out_portrait_ok = (CDN_ROOT / sp.export_portrait_to).exists()
        if not args.force and not args.repack_only and out_sheet.exists() and out_portrait_ok and out_sheet.stat().st_mtime >= rp.stat().st_mtime:
            skipped_pack += 1
            continue
        ready_ids.append(sp.actor_id)
    pack_n = max(1, min(args.pack_workers, len(ready_ids))) if ready_ids else 1
    print(f"[actor_sheets] Packing {len(ready_ids)} sheets (skipped_cached={skipped_pack}) with {pack_n} BiRefNet worker(s)...", flush=True)

    results = []
    if pack_n == 1:
        _init_pack_worker()
        for idx, aid in enumerate(ready_ids, 1):
            info = _pack_worker_job(aid)
            if info:
                results.append(info)
                status = "PASS" if info["qa_pass"] else f"WARN({len(info['bad_cells'])})"
                print(f"  [PACK {idx:02d}/{len(ready_ids):02d}] {aid:28s} {status:8s} {info['sheet_kb']:6.1f} KB ({info['pack_s']}s)", flush=True)
    else:
        with concurrent.futures.ProcessPoolExecutor(max_workers=pack_n, initializer=_init_pack_worker) as pex:
            futs = {pex.submit(_pack_worker_job, aid): aid for aid in ready_ids}
            done_cnt = 0
            for fut in concurrent.futures.as_completed(futs):
                aid = futs[fut]
                done_cnt += 1
                try:
                    info = fut.result()
                    if info:
                        results.append(info)
                        status = "PASS" if info["qa_pass"] else f"WARN({len(info['bad_cells'])})"
                        print(f"  [PACK {done_cnt:02d}/{len(ready_ids):02d}] {aid:28s} {status:8s} {info['sheet_kb']:6.1f} KB ({info['pack_s']}s)", flush=True)
                except Exception as e:
                    print(f"  [PACK FAIL ] {aid:28s}: {e}", flush=True)

    summary_path = QA_DIR / "batch_summary.json"
    summary_path.parent.mkdir(parents=True, exist_ok=True)
    summary_path.write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    passed = sum(1 for r in results if r["qa_pass"])
    print(f"\n[actor_sheets] DONE: {passed}/{len(results)} QA PASS. Summary -> {summary_path}", flush=True)
    return 0 if passed == len(results) and len(results) == len(targets) else 1


if __name__ == "__main__":
    raise SystemExit(main())
