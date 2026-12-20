# ⚡ SvarkaTurbo v2.1 — Multithreading & TPS Core for RimWorld 1.7

[![Version](https://img.shields.io/badge/Version-2.1.0-blue)](https://github.com/SvarkaMods/SvarkaTurbo)
[![License](https://img.shields.io/badge/License-MIT-green)](https://github.com/SvarkaMods/SvarkaTurbo/blob/main/LICENSE)
[![Framework](https://img.shields.io/badge/Framework-SvarkaLib_3.4+-orange)](https://github.com/SvarkaMods/SvarkaLib)

**SvarkaTurbo v2.1** — высокопроизводительное, потокобезопасное ядро оптимизации TPS/FPS и ускорения загрузки для **RimWorld 1.7 (Waylith Engine / .NET 10)** на базе **[SvarkaLib v3.4.0+](https://github.com)**.

Создан для тяжёлых сборок (50–300+ модов) и многоядерных CPU с невысокой частотой: выносит тяжёлые вычисления на свободные ядра, кэширует ресурсоёмкие проверки, сохраняя **минимальный риск для сохранений**.

---

## 📋 Требования (Dependencies)

1. **[SvarkaLib v3.4.0+](https://github.com)** (`packageId: SvarkaMods.SvarkaLib`) — ядро: `TickScheduler`, `FastCache`, `CoreOptimizer`, `AutoSettings`, `SvarkaPatchIfSetting`.
2. **Harmony (`brrainz.harmony`)** *(рекомендуется)* — активирует `HarmonyFastPath`. Без Harmony мод работает в режиме SvarkaLib.

### Порядок загрузки (Load Order)

1 brrainz.harmony
2 Taranchuk.FasterGameLoading (опционально)
3 Ludeon.RimWorld + DLC
4 SvarkaMods.SvarkaLib
5 SvarkaMods.SvarkaTurbo
6 Остальные моды


---

## 🚀 Технологии ускорения

**Гибридная модель: Snapshot-Multithreading + Fast-Path Caching**

### 1. StartupAccelerator — мгновенный старт
Параллельный прогрев `DefDatabase` (`ThingDef`, `RecipeDef`, `PawnKindDef`) через `Parallel.Invoke` за ~200 мс. Убирает фризы 1-2 сек при первом открытии вкладок.

### 2. Combat Fast-Path + AsyncThreatGrid — боевой ускоритель
- **Кэш `GenSight.LineOfSight`** — 18 тиков, сокращает нагрузку на лучи в 4-5 раз.
- **AsyncThreatGrid** — фоновый расчёт дистанций до врагов. Троттлинг ИИ при расстоянии >60 клеток.
- **Адаптивный порог** — зависит от числа врагов (2500/3600/4900).

### 3. Разгрузка базы и производства
- **Negative cache `WorkGiver_DoBill`** — 45 тиков при отсутствии ингредиентов.
- **Кэш `JobGiver_OptimizeApparel`** — 150 тиков при отсутствии лучшей одежды.
- **Кэши `GenTemperature`, `BeautyUtility`, `GlowGrid`, `Reachability`** — привязка к `Map.uniqueID`.
- **Кэш `Room.GetStat` (v2.1)** — по `(roomId, statDefHash)`, TTL 45 тиков. **+15-25% TPS** в середине игры.

### 4. AsyncWildlifeGrid + Speed3Boost
- Фоновое разделение диких животных (радиус 45 клеток).
- XML-патчи: `collideWithPawns=false`, `scanThings=false`.
- Адаптация интервалов под скорость x3/x4.

---

## 🛡️ Защита

### Auto-CPU Topology
| Ядра | Рабочих потоков |
|------|-----------------|
| 2 | 1 |
| 4 | 3 |
| 6-8 | Ядра - 1 (до 6) |
| 12+ | Ядра - 2 (до 8) |

### ConflictGuard
- **Performance Girl / RocketMan** — уступаем дублирующие кэши.
- **RuntimeGC / Performance Optimizer** — `MemoryGuard` в режим совместимости.

### Zero-Leak GC
- Фоновые потоки работают только со snapshot-структурами.
- `CleanupExpired` каждые 600 тиков.

### Odyssey-safe (v2.1)
- `HarmonyFastPath.ClearCaches()` при `Map.Loaded`.
- Защита от ложных хитов при переиспользовании `map.uniqueID`.

### ArrayPool (v2.1)
- `ArrayPool<T>.Shared` в `AsyncThreatGrid` и `AsyncWildlifeGrid`.
- Нулевые аллокации в массовых боях.

---

## 📊 Сравнение с аналогами

| Критерий | **SvarkaTurbo v2.1** | RimThreaded | Rim73 | RuntimeGC |
|----------|:---:|:---:|:---:|:---:|
| RimWorld 1.7 (.NET 10) | ✅ Полная | ❌ | ⚠️ | ⚠️ |
| Большие сборки (60-300 модов) | ✅ 100% | ❌ | ⚠️ | ✅ |
| Риск поломки сохранений | ✅ 0% | ❌ | ⚠️ | ✅ |
| Синергия с PG/RocketMan | ✅ | ❌ | ⚠️ | ⚠️ |
| RoomStats кэш | ✅ | ❌ | ❌ | ❌ |
| ArrayPool буферы | ✅ | ❌ | ❌ | ❌ |
| Odyssey-safe | ✅ | ❌ | ❌ | ❌ |

---

## 📈 Бенчмарк (Q8200 4×2.68 ГГц + 69 модов)

| Сценарий | Без мода | **v2.1** | Прирост |
|----------|:---:|:---:|:---:|
| Вкладки «Постройки» | 1.5-2.0 сек | **<0.2 сек** | -80% |
| Средняя колония (12-15 пешек, x3) | 32-38 FPS | **52-60 FPS** | +45-60% |
| Большая база (25+ пешек, x3) | 20-24 FPS | **38-45 FPS** | +60-80% |
| Массовый рейд (60-100 врагов) | 12-16 FPS | **28-35 FPS** | +80-120% |
| Odyssey reload | Артефакты | **0%** | Фикс |
| GC-фризы в боях | Частые | **Почти нет** | -40-60% |

---

## ⚙️ Настройки

Все в **Настройки → SvarkaTurbo** (через `SvarkaLib.AutoSettings`):

- **Автовыбор потоков** (вкл.) — рекомендуется
- **Ручной лимит потоков** (1-16)
- **Турбо x3/x4** — разгрузка сканеров
- **Оптимизация животных** — AsyncWildlifeGrid + XML
- **Fast-Path кэш** — линия огня, верстаки, среда
- **Адаптивный контроль ЦП** — авто-троттлинг
- **Async-сканер угроз** — многопоточный расчёт
- **MemoryGuard** — фоновая очистка GC
- **Кэш RoomStats (v2.1)** — 15-120 тиков, по умолчанию 45

---

## 🛠 Сборка

1. Установите [.NET 10 SDK](https://microsoft.com).
2. Скопируйте в `Source/Refs/`: `SvarkaLib.dll` (3.4.0+), `Assembly-CSharp.dll`, `Waylith.dll`, `UnityStubs.dll`.
3. Отредактируйте `RIMWORLD_MODS` в `Source/Build.bat`.
4. Запустите `Source/Build.bat` — соберёт DLL, скопирует в Mods, пропишет в `ModsConfig.xml`.

---

## 📄 Лицензия

MIT License. См. [LICENSE](https://github.com/SvarkaMods/SvarkaTurbo/blob/main/LICENSE).
