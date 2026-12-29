# Этап 1 — GPU Core (реализовано и проверено)

Проект: `C:\unitydev\voxel`, Unity **6000.6.0f1**, Direct3D 12, AMD Radeon 780M (7800 МБ VRAM,
compute = true, async readback = true). Всё, что ниже, скомпилировано и прогнано в этом проекте
через Unity CLI; результаты тестов приведены фактическими.

## 1. Что сделано

| Файл | Роль |
|---|---|
| `Runtime/Core/PlanetSettings.cs` | Inspector-настройки → `PlanetParameters` (единственный источник параметров) |
| `Runtime/Core/PlanetGenerator.cs` | Параметры → `PlanetDescGPU` + probe-сетка + bounds |
| `Runtime/Core/PlanetData.cs` | Состояние планеты, ревизия, anchor |
| `Runtime/Core/PlanetCoordinates.cs` | Double-точность, camera-relative, floating origin, lat/lon |
| `Runtime/Core/VoxelPlanetManager.cs` | Жизненный цикл, постановка dispatch, flush, dispose |
| `Runtime/GPU/GPUStructs.cs` | C#-зеркала HLSL-структур + проверка размеров |
| `Runtime/GPU/GPUCapabilities.cs` | Детект возможностей, причина отказа, бюджет памяти |
| `Runtime/GPU/GPUBufferPool.cs` | Пул по классам размера, бюджет, отказ при переполнении, статистика |
| `Runtime/GPU/GPUComputeDispatcher.cs` | Очередь dispatch с захватом биндингов, отменой, профайлер-маркерами |
| `Runtime/GPU/GPUResourceManager.cs` | Именованные persistent-буферы, загрузка без аллокаций |
| `Runtime/Generation/DensityFieldManager.cs` | GPU-пайплайн плотности + CPU fallback + async readback |
| `Runtime/Generation/PlanetParameters.cs` | Параметры планеты (без зависимостей от Unity) |
| `Runtime/Generation/Noise.cs`, `PlanetDensityCpu.cs`, `MathCore.cs` | **CPU-эталон** той же математики (fallback, тесты, физика) |
| `Runtime/Debug/PlanetDensityVisualizer.cs` | Классификация → prefix sum → компакция → indirect args → 1 draw call |
| `Runtime/Debug/PlanetProfiler.cs` | Debug-панель: путь, сетка, инстансы, dispatch, память |
| `Resources/Shaders/Common/PlanetCommon.hlsl` | SDF планеты, шум, пещеры, нависания, палитра |
| `Resources/Shaders/DensityField.compute` | `SampleDensityGrid`, `ComputeGradients`, `SamplePoints` |
| `Resources/Shaders/PrefixSum.compute` | `ComputeBlockSums`, `ScanBlockSums`, `ClearBuffer` |
| `Resources/Shaders/GPUCompaction.compute` | `BuildVoxelFlags`, `CompactVoxels`, `BuildVoxelDrawArgs` |
| `Resources/Shaders/Surface.shader` | URP-шейдер (`UniversalForward` + `DepthOnly`) для procedural indirect draw |
| `Examples/PlanetDemo/PlanetDensityDemo.unity` | Готовая тестовая сцена (создана скриптом, 64³ @ 64 м) |
| `Tests/EditMode`, `Tests/PlayMode` | 37 автотестов |

## 2. Что считается на GPU

В кадровом/генерационном пути на GPU выполняется:

1. Плотность (SDF) в каждой точке сетки — `SampleDensityGrid`.
2. Градиенты (Hermite data) по сетке — `ComputeGradients`.
3. Классификация поверхностных сэмплов — `BuildVoxelFlags`.
4. Блочные суммы, префиксная сумма, тоталы — `ComputeBlockSums`, `ScanBlockSums`.
5. Стабильная компакция в массив инстансов — `CompactVoxels`.
6. Генерация indirect-аргументов — `BuildVoxelDrawArgs`.
7. Отрисовка — `Graphics.RenderPrimitivesIndirect` (SRP-safe путь), **1 draw call** на патч.

CPU: параметры, биндинги, постановка dispatch, flush, бюджеты, жизненный цикл. Ни одного
синхронного readback в кадре; `AsyncGPUReadback` — только по запросу (тесты, профайлер, будущая физика).

## 3. Порядок dispatch и группы

```
Генерация (на ревизию планеты):
  DensityField.SampleGrid     ceil(64/4)^3 = 16^3 = 4096 групп, numthreads(4,4,4)
  DensityField.Gradients      4096 групп

Компакция/визуализация (на ревизию планеты):
  PrefixSum.ClearBuffer ×2    16 групп (1024 слота, numthreads(64))
  BuildVoxelFlags             1024 группы (262144 / 256)
  ComputeBlockSums            1024 группы
  ScanBlockSums               1 группа (numthreads(1024))
  CompactVoxels               1024 группы
  BuildVoxelDrawArgs          1 группа
```

Итого 2 dispatch на генерацию плотности и 7 на подготовку кадра визуализации; при
установившемся режиме — 0 dispatch и 1 draw call в кадр.

## 4. Форматы буферов (Этап 1)

| Буфер | Тип | Stride | Count | Когда обновляется |
|---|---|---|---|---|
| `DensityField.PlanetDesc` | Structured | 128 | 1 | генерация |
| `DensityField.GridDesc` | Structured | 32 | 1 | генерация |
| `DensityField.Density` | Structured | 4 | N³ | генерация |
| `DensityField.Gradient` | Structured | 16 | N³ (xyz grad, w density) | генерация |
| `Viz.Flags` | Structured RW | 4 | N³ | ревизия |
| `Viz.BlockSums` / `BlockOffsets` | Structured RW | 4 | 1024 | ревизия |
| `Viz.TotalCount` | Structured RW | 4 | 1 | ревизия |
| `Viz.Instances` | Structured RW | 32 | ≤ 4 000 000 | ревизия |
| `Viz.DrawArgs` | IndirectArguments | 4 | 4 | ревизия |

Структуры C#/HLSL состоят только из 16-байтных блоков; соответствие размеров проверяется
`GPUStructLayouts.Validate()` при старте и тестом `StructLayouts_MatchHlslStrides`.

## 5. Настройки Inspector (`VoxelPlanetManager > Planet`)

| Поле | По умолчанию | Смысл |
|---|---|---|
| Seed | 1337 | детерминизм планеты |
| RadiusKm | 50 | радиус; 50 км = диаметр 100 км |
| SampleResolution | 64 | сэмплов на ось в probe-сетке (64³ = 262144) |
| VoxelSize | 64 м | шаг сэмплирования = разрешение Hermite/DC |
| SurfaceAnchorDirection | (0.35, 0.18, 0.92) | точка поверхности для патча |
| SeaLevel / SurfaceHeight / SnowLine | −600 / 0 / 1400 м | базовая форма и материалы |
| ContinentScale / Amplitude | 2.5 / 1800 м | континенты, океаны |
| RegionalScale / MountainAmplitude | 7 / 1400 м | горные цепи (ridged) |
| LocalScale / LocalAmplitude | 28 / 220 м | холмы, каньоны (voronoi-борта) |
| OverhangScale / OverhangAmplitude | 260 / 90 м | нависания, козырьки (не heightfield) |
| CaveScale / CaveThreshold / Caveness / CaveAmplitude | 500 / 0.22 / 1 / 220 м | пещеры, тоннели, залы |
| VramFraction | 0.25 | доля VRAM под пул буферов |

## 6. Как запустить

**Сцена.** Открыть проект в Unity 6000.6.0f1 → открыть
`Assets/VoxelPlanetEngine/Examples/PlanetDemo/PlanetDensityDemo.unity` → Play.
Панель профайлера — левый верхний угол (кнопка «Hide/Show»).

**Управление полётом (компонент `PlanetFlyCamera`):**

| Клавиша | Действие |
|---|---|
| W / S / A / D | вперёд-назад, влево-вправо |
| E или Space / Q или Ctrl | вверх / вниз |
| Shift | ускорение ×8 |
| Мышь | обзор (pitch ограничен ±89°, без крена) |
| Колесо мыши | масштаб крейсерской скорости (×1.25 за щелчок) |
| R | вернуть исходную позу камеры |
| Esc / ЛКМ | освободить / захватить курсор |

Скорость по умолчанию 400 м/с, с Shift — 3200 м/с; колесом диапазон 5 … 200 000 м/с.
Компоненту нужен старый Input Manager (`Active Input Handling` = *Input Manager (Old)* или
*Both*), который в проекте и включён; иначе он один раз пишет ошибку в лог и отключается.

**Пересоздать сцену вручную:** меню `Tools > Voxel Planet > Create Density Demo Scene`
или без GUI:

```bash
"C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe" -batchmode -quit \
  -projectPath "C:/unitydev/voxel" \
  -executeMethod VoxelPlanetEngine.EditorTools.PlanetDemoMenu.CreateDensityDemoScene
```

**Тесты (именно эти команды использовались):**

```bash
Unity test --mode EditMode --output Logs/editmode-results.xml
Unity test --mode PlayMode --output Logs/playmode-results.xml
```

## 7. Фактические результаты проверки

| Проверка | Результат |
|---|---|
| Компиляция всех сборок (Runtime, Examples, Editor, 3 тестовых) | без ошибок, без warning'ов |
| Активный пайплайн | **UniversalRenderPipelineAsset (URP 17.6.0)** — проверено логом в PlayMode-тесте |
| EditMode-тесты | **30 / 30 passed** |
| PlayMode-тесты | **7 / 7 passed** |
| GPU vs CPU, плотность (8000 сэмплов, воксель 64 м) | max abs = **0.0366 м**, mean = **0.0012 м**, расхождений знака **0** |
| GPU vs CPU, градиенты | max abs = **0.00043** |
| GPU vs CPU, точечные сэмплы | max abs = **0.0047 м** |
| GPU prefix sum (7 блоков, 810 флагов) | total с GPU = **810**, offset'ы совпали с CPU exclusive scan |
| Компакция (24³ = 13824 сэмпла) | **1382** поверхностных вокселя, 54 блока, 1 indirect draw |
| Детерминизм GPU между запусками | побитово одинаково |
| Полный probe 64³ (262144 сэмпла) | CPU submit **0.04 мс**, 2 dispatch, до готовности **8 мс**, плотность+градиенты **5.0 МБ** |
| Память | бюджет **1957 МБ**, занято **14.0 МБ**, 12 persistent-буферов, 0 overflow |

## 8. Честные ограничения этапа

1. **Меша Dual Contouring ещё нет** (этап 3). Сейчас поверхность визуализируется
   компактными боксами по сэмплам плотности — это диагностическая визуализация поля
   плотности, а не финальная геометрия. Октодерево (этап 2), стыковка LOD (этап 4),
   стриминг (этап 6), физика (этап 9) — не реализованы, их проектные решения зафиксированы
   в `Documentation/ARCHITECTURE.md`.
2. **Вырезание пещер — вычитание, а не SDF-операция.** Поэтому |∇| у стен пещер достигает
   ~10–30 /м вместо 1. Тест `CarvedField_HasNoJumpDiscontinuity` подтверждает отсутствие
   разрывов, но для QEF (этап 3) нормали нужно нормализовать, а вершины — зажимать в ячейке;
   это уже заложено в проект этапа 3. Альтернатива — перейти на честную SDF-операцию
   объединения тоннелей.
3. **GPU-время ядер не измерено**: на машине нет GPU-таймера в этом пайплайне. Измерены
   CPU-подготовка (0.04 мс), число dispatch, объём памяти и время до готовности кадра;
   для GPU-мс нужен `Profiler`/RenderDoc-захват — не заявляю цифры, которых не мерил.
4. **Визуальный результат не проверялся глазами**: сцена создана и тесты подтверждают
   корректность данных и отсутствие ошибок шейдеров, но скриншотов/рендера я не снимал.
   Проверить визуально: открыть сцену и нажать Play.
5. **Только compute-путь быстрый.** Без SM 4.5 включается CPU-эталон (медленно, для 64³ —
   секунды); это осознанный fallback, а не рабочий режим.
6. **Ограничение prefix-sum пасса:** 1024 блока = 262144 сэмпла на один вызов. Визуализатор
   отказывается работать с большей сеткой и пишет причину в лог, вместо тихой потери геометрии.
   Иерархический многоуровневый scan появится вместе с октодеревом (этап 2).
7. **Пайплайн — только URP.** Проект переведён на Universal Render Pipeline **17.6.0**
   (Built-in RP в Unity 6 помечен deprecated). Ассеты пайплайна лежат в `Assets/Settings`
   (`PC_RPAsset`, `PC_Renderer`, `UniversalRenderPipelineGlobalSettings`), они назначены через
   `QualitySettings`. Шейдер `VoxelPlanet/Surface` — URP-пассы `UniversalForward` + `DepthOnly`,
   отрисовка идёт через `Graphics.RenderPrimitivesIndirect` с `GraphicsBuffer` (совместимо с
   RenderGraph). На Built-in RP движок больше не рассчитан.

## 9. Следующий этап

Этап 2 — Sparse Octree: GPU-аллокация/освобождение узлов, free list, subdivide/merge,
2:1-балансировка, frustum culling и LOD-выбор на GPU. Интерфейсы Этапа 1
(`GPUResourceManager`, `GPUComputeDispatcher.DispatchBuilder`, `DensityFieldManager`,
`PlanetDescGPU`, `DensityGridDescGPU`) остаются без изменений — этап 2 добавляет только
новые модули поверх них.
