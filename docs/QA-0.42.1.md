# Первый проход QA · LethalTrauma 0.42.1 Alpha

16 декабря 2026 г. · main · `accd5e010dc0f04904737eaeb5eead87ba69bc6f` · v20

**Приёмка остаётся открытой.** Проверены исходники и автоматические сценарии. Первый запуск выполнен на указанном коммите с посторонними локальными изменениями только в AGENTS.md и .serena. Следующие 40 проверок добавлены в tests/PassOne.cs и подключены в конце tests/Program.cs после базового прогона. Код плагина не менялся. Запусков в Unity Editor, игровых испытаний и изменений сохранений не было.

## Воспроизведение и артефакты

PowerShell, SDK 10.0.405, BepInEx 5.4.23.5, Unity v2022.3.62.7762112 по LogOutput.log. Номер билда игры не подтверждён. Steam v81 относится к справочному пакету. SHA-256 локальной Assembly-CSharp.dll равен `774EFCF54CF475373938643AC32D5529755F12C86F3FA29735E2F7D00C2309F7`.

Профиль lt.survival.lethaltrauma.cfg имеет SHA-256 `9320DB6DD1163272CA91376BED955C9B3A8DC6433ECA9FC289698EC5ADB91F5B`. Status=R, Carry=Y, InspectMigrated025=true, SoloKeys=true, SeverDamage=50. В конфигурации включена диагностика, по умолчанию SoloKeys=false. Журнал объявляет 29 плагинов, содержит 28 записей Loading. Ниже перечислены именно они.

Выполнены dotnet clean -c Release для tests, src и compat, затем оба блока из [PLAN.md](../PLAN.md) в указанном порядке. Managed взят из `D:\Qbittorent\Lethal Company\Lethal Company\Lethal Company_Data\Managed`. Все 11 этапов с повторным запуском завершились с кодом 0. Предупреждений сборки и изменений отслеживаемых lock-файлов нет. Локальные копии и журналы сохранены в `%TEMP%\qa421-1797430937922`. После пересборки в src/bin лежит вариант Managed.

| Артефакт | SHA-256 |
|---|---|
| default.dll, Steam reference | `389DD045178D6FBE7D09E8C118578886241A5B2219A3E62DA09B4F6E91187910` |
| managed.dll, локальные игровые библиотеки | `5DD55426D8BE0FA772DA08750D9DE75992FF4534A82619B8DBFFA3338A918FDD` |
| [Поставка v0.42.1](https://github.com/fudamx/LethalTrauma/releases/tag/v0.42.1) и BepInEx/plugins/LethalTrauma/LethalTrauma.dll | `D2D125278C182A634FAC8792BB7A9348B9C8FCD00BBC6A66A3A6E1F9CA329592` |
| tests.log и repeat.log, по 1138 проверок | `181876181FA2B41D13CE35962FBDED8ED4D19226DB999943858047CCB122A3B9` |
| extra.log и extra2.log, по 1178 проверок | `F5EB76C0B8F18E56CBA110B05EA9D5A5598DC67150499A2BDABB9B4C0B06143C` |

## Выводы по исходникам и поставке

- **SRC-01, частично.** Перечень файлов, подключений Harmony, настроек и Op ниже. Дополнительные привязки вне Plugin.cs находятся в CameraMotion.cs:14 (CameraMotion) и Stains.cs:29–31 (WipeVisor, BloodIntensity, BloodScent). Для всех механизмов за пределами выбранных разделов ещё нет соответствия один к одному с тестами.
- **SRC-02, пройдено.** Плагин netstandard2.1, BepInEx.Core 5.4.21 и GameLibs.Steam 81.0.5-ngd.0 либо локальный Managed. Тесты net8.0 с HarmonyX 2.16.1 подхватывают исходники по ../src/*.cs с исключениями Unity-представлений. FakeNet и заглушки находятся в tests. В src они не подключены. Compat использует Mono.Cecil 0.11.6.
- **SRC-03, частично.** В исходниках не найдено TODO, FIXME, пустых catch, NotImplementedException, директив подавления предупреждений и абсолютных путей Windows. Plugin.cs:127–133 отключает плагин и снимает патчи при ошибке установки. Cargo пишет предупреждения при ошибках ES3. Imitation допускает отсутствие необязательной интеграции. Не моделировался каждый отказ и не исключены все временные возвраты.
- **SRC-04, пройдено.** 1138 проверок против 1138 при выпуске. Дополнительные тесты запускаются той же командой `dotnet run --project tests -c Release --no-restore` и дают 1178.
- **SRC-05, пробел покрытия.** 80 методов, 0 ошибок. Первая группа compat проверяет 44 цели. Извлечение целей ограничено GameHooks.cs и ручными дополнениями. В частности нет отдельных проверок Terminal.RotateShipDecorSelection и IngamePlayerSettings.ChangeMasterVolume. Проверка сигнатур и мест вставки IL выборочная. Проверена одна установка.
- **SRC-06, различие артефактов.** Установлена одна DLL версии 0.42.1.0, в журнале есть «Lethal Trauma 0.42.1 loaded». Для следующего игрового прохода выбрана поставка GitHub. Нельзя приписывать ей результаты запуска локальной пересборки. Причина побайтовой разницы не устанавливалась. Установка оставлена без изменений.
- **SRC-07, частично.** Check выбрасывает исключение при ошибке. Проверены повторные прогоны в штатном порядке. Перестановка тестов, все случайные входы и полная матрица границ не проверены. Исключения по сценариям перечислены ниже.
- **RUN-05, частично.** Проект, BepInPlugin, строка загрузки, Atmosphere, заголовки README и GUIDE, ссылка загрузки и Wire.Channel согласованы. Старые v11/v12 встречаются в истории. GUIDE во введении указывает Managed, тогда как release.yml собирает без ManagedDir со справочным пакетом. Отделить описание локальной сборки от поставки. Полная сверка всех таблиц управления и ограничений остаётся открытой.
- **RUN-06, пройдено.** release.yml запускает locked restore, тесты, Release и загрузку одного файла. GitHub подтвердил один файл LethalTrauma.dll размером 678912 байт. У идентичного установленного файла через метаданные подтверждены LethalTrauma.Bandage.png и LethalTrauma.Splint.png. Внешних игровых библиотек, конфигураций и логов в поставке нет.

## Что именно проверено в логике

- **SYS.** Plugin.cs:99–104 выполняет однократное H → R, :377 и :500 проверяют SoloKeys и число подключений. При выгрузке вызывается UnpatchSelf. SYS-07 подтвердил неизменность пяти показателей при нулевом шаге после укола. Это не проверка каждого таймера.
- **MED.** TraumaState.Consecutive сбрасывает серию при смене источника или спустя строго больше 6 с от начала. Проверены 5,999 / 6 / 6,001 с. MED-05 проходит маски 0–15, перелом, наложение шины, потерю, повторную потерю, удар и повторное лечение. Подтверждено отсутствие флагов шины и перелома после потери.
- **AIR и PSY.** Порог в Respiration и Acoustics строгий, ниже 0,75. Новый тест 76/75/74 относится к флагу голоса. Для дыхания остаётся точная граница рефлекса. Vitals.Classify переключает стадии при 0,20 / 0,45 / 0,70 / 0,88.
- **Помощь.** World.InjectionRange использует квадрат 2,2 м и WithinReach. RescueView проверяет дистанцию 2,2 м. FieldSession проверяет цель и сбрасывает Begin при завершении. Этого недостаточно для подтверждения конкурирующих действий на двух машинах. MedicalShop берёт цены из MedicalKit.Price. Сверены носилки 75, кровь 50, адреналин 45, протезы 40/110.
- **EPI-04.** Response.StageFor и Inject дают 1/1/2 и 2/2/3 по обе стороны 1,1 и 2,1. Повтор через 89,9/90/90,1 с даёт 2/1/1. Падение нагрузки после укола не отменяет назначенные последствия. При отладке теста отдельно учтён накопленный урон предыдущего спада 20 HP перед проверкой следующих 40 HP.
- **NET-02/03.** Wire.cs использует lt.survival.lethaltrauma/v20. На FakeNet переданы все 27 операций в обе стороны. Проверены поля, размеры 68/69/11/15, 5 стадий × 8 масок, 20 участков в двух словах анатомии, идентификаторы 0 и ulong.MaxValue, все 38 416 вариантов четырёх ячеек. В ECG-01 проверены стадии 0–3, знак, пульс, кровь и SpO₂. Для NET-07 по коду FieldSession.Read снимает Eyes после 0,6 с у сознательного игрока и отклоняет отчёт после 3 с. Реальные задержки не воспроизводились.

## Матрица разделов 2–6 и 11

Приведён один пример на строку. Если указан смежный тест, он не заменяет проверку из последнего столбца. Сценарии только И/С вне первого прохода. Все имена взяты из фактического вывода Check.

### SYS · Plugin.cs, Native.cs, GameHooks.cs, Effects.cs, CaseMenu.cs, FrameWindow.cs, Training.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| SYS-01 | К И | `fallback with runtime game version logged` | готовность камеры и HUD |
| SYS-02 | К И | `sprint action passes through while healthy` | все оригиналы Harmony |
| SYS-03 | К И | `unload` | повторное лобби |
| SYS-04 | К Т | — | миграция старого файла и переназначение |
| SYS-05 | И | — | только И |
| SYS-06 | К И С | `spawn training patient alone` | смена состава лобби |
| SYS-07 | К Т | `SYS-07 zero delta vitals` | полная матрица FPS |
| SYS-08 | К И | `unload` | парность освобождения всех ресурсов |

### MED · InjuryRules.cs, TraumaState.cs, Anatomy.cs, RegionalInjuries.cs, Contacts.cs, Separation.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| MED-01 | К Т | `sever threshold Snipping 49` | таблица всех источников |
| MED-02 | К Т И | `second hit neither interrupts nor restarts timer` | двойной учёт одного события |
| MED-03 | Т | `MED-03 initial six-second window` | лечение, орбита и изменение SeverDamage |
| MED-04 | Т И | `pose only transforms referenced vertices across submeshes` | матрица поз и направлений |
| MED-05 | Т | `MED-05 fracture splint loss mask 15` | Пройдено |
| MED-06 | К Т | `pelvis and lung effects stack` | все комбинации и независимые сроки |
| MED-07 | Т И | `pressure wrap persists on the treated thigh` | 15/30 HP с повтором |
| MED-08 | Т И | `crash restores blood loss threshold` | все причины потери сознания |
| MED-09 | И С | — | только И/С |
| MED-10 | К Т И | `new round restores all limbs` | сравнение каждого поля |

### AIR · Respiration.cs, Oxygen.cs, RespiratoryRig.cs, BreathSound.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| AIR-01 | К Т И | `press sounds before the next gas step` | реальный звук |
| AIR-02 | Т И | `exhale scales only with inhalation time` | синхронность звука |
| AIR-03 | Т И | `cough exactly at deadline False` | пульс и звук |
| AIR-04 | К Т И | `AIR-04 voice SpO2 75` | 76/75/74 проверены для голоса, не для всего рефлекса |
| AIR-05 | Т И | `airway irritant provokes cough` | сочетания нагрузки |
| AIR-06 | Т И С | `mask expires` | второй игрок |

### PSY · Vitals.cs, Atmosphere.cs, Survival.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| PSY-01 | К Т И | `unlit isolation builds fear` | граница 15 м |
| PSY-02 | Т И | `witness impulse bounded` | все стимулы отдельно |
| PSY-03 | Т И | `stress boundary 0,88` | обратный переход |
| PSY-04 | Т И | `slow controlled breathing eases panic` | границы 2,5 и 7 с |

### MOV · MotionRules.cs, CrawlMotion.cs, JointMotion.cs, SlotHud.cs, Native.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| MOV-01 | Т И | `loss of one leg leaves crawl only` | измерение скорости |
| MOV-02 | Т И | `second leg splint improves gait` | полная матрица шин |
| MOV-03 | К И | `low ceiling prevents standing` | двери |
| MOV-04 | К Т И | `consistent crawl distance at 30 and 120 fps 11` | все уклоны |
| MOV-05 | Т И С | `lost slots spill their actual items` | сеть |
| MOV-06 | И С | — | только И/С |

### EVAC · Transfers.cs, Rescue.cs, RescueView.cs, World.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| EVAC-01 | К Т С | `out of range lift denied` | дистанция и препятствия |
| EVAC-02 | С | — | только С |
| EVAC-03 | К Т С | `helper disconnect releases stretcher` | одновременный захват |
| EVAC-04 | И С | — | только И/С |
| EVAC-05 | К Т И С | `tactical litter remains secured on ladder` | варианты развёртывания |
| EVAC-06 | И С | — | только И/С |
| EVAC-07 | С | — | только С |

### EXAM · RescueView.cs, MedicineView.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| EXAM-01 | К И С | `three examination zones` | 2,19–2,21 м |
| EXAM-02 | И С | — | только И/С |
| EXAM-03 | И С | — | только И/С |

### BAY · MedicalCot.cs, RescueView.cs, RecoveryRules.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| BAY-01 | К Т И С | `0.29 shop / Blood Bag` | границы запаса |
| BAY-02 | К Т И С | `clinical completion restores limb and oxygen` | полный курс с клиентом |

### AID · Medicine.cs, MedicineView.cs, FieldSession.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| AID-01 | К Т И С | `multiplayer physical bandage` | каждый предмет |
| AID-02 | Т И | `dressing stops only external bleeding` | все сочетания кровотечений |
| AID-03 | Т И | `transfusion restores blood without stopping a wound` | границы времени |
| AID-04 | Т И С | `one-handed dressing takes three seconds` | длительности всех предметов |
| AID-05 | К Т С | `only first helper spends a splint` | повтор и отмена |

### BAG · Cases.cs, CaseMenu.cs, Vitals.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| BAG-01 | К Т И | `empty belt bag converted only on request` | все варианты распознавания |
| BAG-02 | Т И С | `NET-03 four slots both encodings` | переполнение у клиента |
| BAG-03 | И С | — | только И/С |
| BAG-04 | И С | — | только И/С |

### SHOP · MedicalShop.cs, ShopPrices.cs, Vitals.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| SHOP-01 | К Т И | `shop prices` | отмена и недостаток средств по каждой позиции |

### SAVE · Cargo.cs, Cases.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| SAVE-01 | К И С | `vanilla cargo unchanged` | слот и перезапуск |
| SAVE-02 | К Т И | `reject malformed cargo` | сопоставление индексов ES3 |
| SAVE-03 | И | — | только И/С |

### EPI · Response.cs, TraumaState.cs, Medicine.cs, FieldSession.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| EPI-01 | К Т И С | `0.29 shop / Epinephrine Auto-Injector` | обе команды в терминале |
| EPI-02 | И С | — | только И/С |
| EPI-03 | К Т И | `independent clearance` | время инъекции в игре |
| EPI-04 | К Т | `EPI-04 reinject 90` | Пройдено |
| EPI-05 | Т И | `safe surge lasts 35s` | игровая скорость |
| EPI-06 | Т И | `air blackout at expiry` | устранённая гипоксия |
| EPI-07 | К Т И С | `scanner strain` | сетевой повтор |
| EPI-08 | И С | — | только И/С |
| EPI-09 | К Т И | `strain damage once` | списание HP в игре |
| EPI-10 | К Т И С | `arrest damage once` | реальная телеметрия |
| EPI-11 | К Т И С | `cot restores circulation` | курс с напарником |
| EPI-12 | К Т С | `new day clears overdose` | два медика и все сбросы |

### PRO · Prosthetics.cs, ProstheticView.cs, FieldSession.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| PRO-01 | К Т И С | `0.29 shop / Basic Mechanical Prosthetic` | оплата |
| PRO-02 | Т И С | `prosthesis out of range cancels` | точные дистанции |
| PRO-03 | К Т И С | `partial dressing still bleeds` | полный цикл перевязок |
| PRO-04 | Т И С | `basic leg releases crawl and allows reduced sprint` | темп и звук |
| PRO-05 | К И С | `scanner distinguishes bionic arm` | поздний вход |
| PRO-06 | Т И С | `new round restores all limbs` | все варианты восстановления |

### NET · FieldSession.cs, Wire.cs, Transfers.cs, Acoustics.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| NET-01 | К Т | `NET-02 v20 all ops and lengths from 0` | нет полной таблицы отказов |
| NET-02 | К Т | `NET-02 v20 all ops and lengths from 1` | Пройдено |
| NET-03 | Т | `NET-03 stress flags and anatomy from 1` | Пройдено |
| NET-04 | К Т | `malformed sound ignored by host` | все штатные отказы |
| NET-05 | К Т С | `prosthesis out of range cancels` | сравнение состояния всех участников |
| NET-06 | Т С | `duplicate transfer cannot spawn two items` | запоздалые ответы |
| NET-07 | К Т С | `remote recovery` | границы 0,6/3 с |
| NET-08 | С | — | только С |
| NET-09 | К С | `helper disconnect releases stretcher` | повторное подключение |

### ECG · Telemetry.cs, TraumaState.cs, BedsideSignal.cs

| ID | Методы | Пример проверки или близкий сценарий | Осталось подтвердить |
|---|---|---|---|
| ECG-01 | К Т С | `ECG-01 signed status from 1` | резерв и боль независимо, переключение |
| ECG-02 | И С | — | только И/С |
| ECG-03 | К Т И С | `toxic ECG` | сравнение всех дисплеев |

## Инвентаризация SRC-01 и SRC-05

В src 74 файла на верхнем уровне. Кроме перечисленных ниже C# сюда входят LethalTrauma.csproj, packages.lock.json, Bandage.png и Splint.png. В таблице приведены координаты атрибутов Harmony и вызовов AccessTools в исходном коммите. Динамические цели требуют дополнительной сверки.

| Исходник | Строки регистрации или поиска |
|---|---|
| Acoustics.cs | — |
| Anatomy.cs | — |
| Atmosphere.cs | 371 |
| BedProfile.cs | — |
| BedsideScreen.cs | — |
| BedsideSignal.cs | — |
| Board.cs | — |
| BoneNames.cs | — |
| BreathSound.cs | — |
| CameraMotion.cs | 32, 68, 76, 99 |
| Cargo.cs | 67, 74, 75, 80, 83, 88, 99, 125 |
| CaseMenu.cs | — |
| Cases.cs | — |
| ContactBlood.cs | — |
| Contacts.cs | 10, 33, 36 |
| CotFinish.cs | — |
| CotModel.cs | — |
| CotPattern.cs | — |
| CotPrint.cs | — |
| CrawlMotion.cs | — |
| Creatures.cs | 140, 146, 156, 162, 191, 196, 205, 214, 225, 236 |
| Effects.cs | 361, 367 |
| FieldSession.cs | — |
| FrameWindow.cs | — |
| GameHooks.cs | 10, 16, 29, 57, 63, 148, 149, 150, 163, 172, 202, 211, 219, 228, 237, 247, 278, 285, 288, 296, 310, 318, 343, 356, 363, 373, 383, 390, 401, 402, 403, 450, 457, 486, 495 |
| Gauge.cs | — |
| GeometryIndex.cs | — |
| GlassRules.cs | — |
| Imitation.cs | — |
| InjuryRules.cs | — |
| JointMotion.cs | — |
| MedicalCot.cs | 49, 62, 86, 156 |
| MedicalShop.cs | 13, 22, 129, 148, 153 |
| Medicine.cs | — |
| MedicineView.cs | — |
| MotionRules.cs | — |
| Native.cs | — |
| Oxygen.cs | — |
| PanelLayout.cs | — |
| Plugin.cs | — |
| Prosthetics.cs | — |
| ProstheticView.cs | — |
| RecoveryRules.cs | — |
| RegionalInjuries.cs | — |
| Rescue.cs | — |
| RescueView.cs | — |
| Respiration.cs | — |
| RespiratoryRig.cs | 20, 145, 178, 184, 198 |
| Response.cs | — |
| Rig.cs | 1977, 1994, 2001 |
| Separation.cs | 380 |
| ShopPrices.cs | — |
| SlotHud.cs | — |
| Spiral.cs | — |
| Stains.cs | — |
| SuitEdges.cs | — |
| Survival.cs | — |
| Telemetry.cs | 66, 73 |
| ThighCaps.cs | — |
| TraceRules.cs | — |
| Training.cs | — |
| Transfers.cs | — |
| TraumaHud.cs | — |
| TraumaState.cs | — |
| TraumaWorld.cs | — |
| Visor.cs | — |
| Vitals.cs | — |
| WeatherGlass.cs | — |
| Wire.cs | — |
| World.cs | — |

### Статические цели без отдельного подтверждения в выводе compat

Это пробелы покрытия. Отсутствие строки не означает отказ патча.

- Atmosphere.cs — RoundManager.PlayAudibleNoise
- Creatures.cs — PlayerControllerB.IHittable.Hit
- Creatures.cs — MouthDogAI.KillPlayerServerRpc
- Creatures.cs — FlowermanAI.Update
- Creatures.cs — EnemyAI.HitEnemyOnLocalClient
- Creatures.cs — EnemyAI.HitEnemyClientRpc
- Creatures.cs — EnemyAI.PlayerIsTargetable
- Creatures.cs — EnemyAI.CheckLineOfSightForPlayer
- Creatures.cs — EnemyAI.CheckLineOfSightForClosestPlayer
- Creatures.cs — EnemyAI.TargetClosestPlayer
- Effects.cs — IngamePlayerSettings.ChangeMasterVolume
- Effects.cs — HUDManager.UnderwaterScreenFilters
- MedicalCot.cs — GameNetworkManager.Start
- MedicalCot.cs — StartOfRound.Awake
- MedicalCot.cs — Terminal.RotateShipDecorSelection
- RespiratoryRig.cs — SteamValveHazard.Update
- Telemetry.cs — StormyWeather.PlayThunderEffects

### Настройки и сохранение

- Plugin.cs:77 — Comfort
- Plugin.cs:79 — BreathVolume
- Plugin.cs:80 — HeartbeatVolume
- Plugin.cs:81 — RingingVolume
- Plugin.cs:83 — Comfort, Glare
- Plugin.cs:85 — Interface, NativePanels
- Plugin.cs:86 — Controls, Carry
- Plugin.cs:87 — Trauma, BlackoutSeconds
- Plugin.cs:88 — Trauma, SecondsPerMissingLimb
- Plugin.cs:89 — SeverDamage
- Plugin.cs:90 — Trauma, HeadDelaySeconds
- Plugin.cs:92 — LegDamage
- Plugin.cs:93 — ArmDamage
- Plugin.cs:94 — Trauma, WoundDamage
- Plugin.cs:97 — Breathing, AirSeconds
- Plugin.cs:99 — Controls, Status
- Plugin.cs:100 — Controls, InspectMigrated025
- Plugin.cs:106 — Controls, Prone
- Plugin.cs:107 — Controls, Treat
- Plugin.cs:108 — Controls, Help
- Plugin.cs:109 — Controls, BreathKey
- Plugin.cs:110 — Controls, Blink
- Plugin.cs:111 — Medical, AdditionalNames
- Plugin.cs:113 — Controls, OpenMedicalCase
- Plugin.cs:114 — Controls, CycleMedicalSlot
- Plugin.cs:115 — Controls, DropMedical
- Plugin.cs:116 — Controls, TakeMedical
- Plugin.cs:117 — Testing, SoloKeys
- Plugin.cs:137 — Trauma

Cargo.cs хранит LethalTrauma_Cargo_v1 в ES3 по имени сохранения. Cases.Encode и MedicalKit.Pack кодируют предмет и содержимое. Койка использует корабельную систему разблокировок. Проверка реальных слотов не проводилась.

### Сетевые операции

FieldSession.Request передаёт локальный запрос хоста прямо в Host, клиентский через Wire.ToHost. В Receive клиент принимает ответы от отправителя 0. Ниже приведены места использования каждой операции для дальнейшего разбора разрешённых состояний и отказов.

- Status — FieldSession:151,186,286,336,536 · Transfers:75 · Wire:57,68,108,120
- Begin — FieldSession:162,186,369,371,411,435
- Complete — FieldSession:162,369,371,424
- Drop — FieldSession:174,470
- Pickup — FieldSession:177,481
- Inventory — FieldSession:240
- Treated — FieldSession:466,564
- Spawn — FieldSession:53,317,474,584
- Taken — FieldSession:486,592
- Rejected — FieldSession:494,561
- Convert — FieldSession:182,362
- Move — FieldSession:180,407
- Part — Cargo:137 · FieldSession:533 · Transfers:66,88
- Lift — FieldSession:186,342,343 · Transfers:53
- Release — FieldSession:186,341 · Transfers:54
- CarryState — FieldSession:533 · Transfers:180,194
- Motion — FieldSession:532 · Native:476
- Inhale — FieldSession:222,274,281,521 · Wire:38,41,83,88,109
- Trace — FieldSession:520 · Separation:176,206 · Stains:439
- MaskedCut — FieldSession:519 · Separation:396
- Stain — FieldSession:206,217,263,311,513 · Wire:48,51,94,102,109
- CancelAid — FieldSession:168,340
- Take — FieldSession:82,351,469
- Connect — FieldSession:186,349 · Oxygen:61
- Circuit — FieldSession:262,512 · Oxygen:15
- FreeWeb — FieldSession:114,186,255,259,535
- RescueAction — FieldSession:253,511 · Rescue:63 · RescueView:43,54,70,74,125,139

### Окружение по последнему журналу загрузки

LethalConfig 1.4.6, Starlancer AI Fix 3.13.2, Chameleon 2.4.6, Mask Fixes 1.6.3, StaticNetcodeLib 1.2.0, Coroner 2.3.0, ImmersiveEntrance 1.1.3, SellMyScrap v73+ 1.15.3, SellMyScrap v40-v72 1.15.3, LethalLib 1.2.0, CSync 5.0.1, Lethal Company Input Utils 0.7.14, Interactive Terminal API 1.3.3, More Ship Upgrades 3.14.1, MCP Helper Server 1.0.0, Camera Overhaul 1.4.1, LethalSettings 1.4.1, BrutalCompanyMinus 0.13.22, TooManyEmotes 2.3.12, Gachi Radio 1.6.4, HDLCPatch 1.4.1, Lethal Trauma 0.42.1, MoreCompany 1.14.0, ItemQuickSwitchMod 1.1.0, Better Item Scan 3.0.0.2, Mirage.Core 1.0.4, Mirage 1.29.2, MaskedInvisFix 0.0.3

## Проход 2 · локальный хост · 16 декабря 2026 г.

Использован опубликованный файл из таблицы выше. Проверка только через BepInEx MCP в Lethal Company. Сохранение `LTQA421_1797431633179` назначено до ConfirmHostButton, проверено по currentSaveFileName в мире. LAN, gameVersionNum=10031, 0 подключённых клиентов, SoloKeys=true, 2560×1440. Тестовые предметы выдавались в этом мире. Временные диагностические компоненты существовали внутри процесса игры. Их код не входит в поставку.

**Как читать результаты.** «Ввод» означает изменение клавиатурного состояния Input System. «Вызов» означает прямое обращение к обработчику на игровом объекте. «Модель» означает вызов правила загруженной DLL с заданными параметрами. Это не заменяет весь путь от физического устройства. Длительности ниже измерены в игровом времени. Сценарии С не подтверждены.

### Первый запуск

| ID | Наблюдение | Результат и границы |
|---|---|---|
| SYS-01/03/06 | Локальный хост появился с управляемым игроком, полем, камерой, терминалом и HUD. SoloKeys=true, Alt+1, F8 и F9 через SoloTest меняют тело. | Частично. Первая сессия завершилась во время проверки, причина не установлена. |
| SYS-05 | Предмет 215, Q и вызов TryActivate для адреналина. По очереди установлены isTypingChat, inTerminalMenu и quickMenuManager.isMenuOpen. Во всех трёх случаях Inhale/Hold → Exhale, Treatment → None. После отпускания через ReleaseSupply и снятия флага releaseToContinue=false, disableLookInput=false, Locked, visible=false. | На уровне флагов пройдено. До отпускания сохранялся ID действия. Физическая мышь и реальные окна требуют отдельной проверки. |
| AIR-01–04 | Без Q LungAir 0,541 → 0,235 при SpO₂=1. При старте с 0,001 до Hold прошло 1,592 с. В другом цикле Hold на 0,775 с, Cough на 20,778 с. После отпускания Q появился Exhale, Fog=0,684. | Подтверждены вдох, выдох и 20,003 с покоя. Без ручного дыхания наблюдались гипоксия и обморок. |
| VIS-01/02/04/06, AUD-05 | adapt=0,8999999, HeadMotion.External=true при Camera Overhaul 1.4.1. Canvas стекла −1, HUD 0. Снимок обморока от гипоксии чёрный с надписью, без серой заливки. Фильтр слушателя 480 Гц, после восстановления выключен, mix=0. | Нет измерения угла без внешнего плагина и полной проверки перекрытий всех слоёв. |
| BAY-01/02 | Обе команды buy medbay и buy medicalcot дали ID 34 и 120 кредитов. Для покупки временно увеличены кредиты 60 → 180, после подтверждения 60. Через обработчик Y пациент уложен, кровотечение 0, запас 3 → 2. Монитор показал 78 BPM и 100% вместе с данными пациента. После выхода BloodBag 219 и обработчик Y вернули 3. Повтор не дал лишнего заряда. | После второго курса с протезом OnCot=false, SocketStatus=0, скорость 1, прыжок доступен. Точное время окончания не замерено. |
| EPI-03–11 | Три разных предмета 215, 216 и 218. Вызов TryActivate с выдержкой до завершения. Расчётное начало 958,70 с, спад 993,70 с, 174 BPM. Вторая доза на 998,26 с дала 219 BPM. Третья на 1013,10 с дала 250 BPM. На 1018,10 с Arrest и Down, BPM 0. Wake не снял арест, самостоятельный запрос Admit отклонён. | На орбите осталось 100 HP. Следующий тест начат после диагностического F9. Реальное спасение напарником не проверено. |
| PRO-03/04/06, MOV-01 | Потеря левой ноги, кровотечение 2 → 1 → 0, статус культи 3 → 3 → 0 после двух ApplyCare. Прямой Fit после перевязок. Без опоры скорость 0,18, Basic 0,75 без прыжка, Bionic 1 с прыжком. | Подтверждены значения модели и сброс койкой. Fit сам по себе не проверяет наведение. |
| MOV-04 | Вызов MotionRules.Downhill на нормали 30° при проекциях −1 / −0,707 / 0 / 0,707 / 1 дал 0,672 / 0,792 / 1 / 1,068 / 1,108. | Только расчёт, не секундомер на склоне. |
| PERF-03/04 | Alt+F3 через SoloTest, Diagnostic=true. На корабле 202 кадра, среднее 9,93 мс, p95 6,05 мс. Лечение 181 кадр, 11,05 / 12,15 мс. Смена протеза 111 кадров, 18,07 / 42,42 мс. | Короткие окна с активным MCP. В конце первого журнала выброс 118,96 / 36,36 мс за 139 кадров. С предыдущей версией не сравнивалось. |
| PERF-03 | LT_BENCH=1 только в дочернем PowerShell, 1178 проверок. Первый проход обычный 254,39 мс / 232 Б, индексированный 33,14 мс / 0 Б. Повтор 85,77 / 32,57 мс и 0 Б у обоих. | Локальный журнал %TEMP%/QA2bench.log. |
| PERF-06 | Первый журнал сохранён в %TEMP%/QA2orbit.log. Один NullReferenceException в BrutalCompanyMinus.UI.Start, одна ошибка вызова несуществующего BedCheck.Vital у диагностического компонента. | Покадрового потока исключений не найдено. Причинной связи с завершением процесса не установлено. |

### Повторный запуск · Experimentation

Тот же отдельный профиль, LAN без клиентов, окно 2560×1351. Вызовы через MCP. Перед сериями применялся SoloTest F9. Для отдельных опытов поднимались HP тестового персонажа до 100 и пополнялся кислород. Эти опыты не доказывают естественное восстановление. Цифры относятся к разным сериям.

| ID | Наблюдение | Граница проверки |
|---|---|---|
| SYS-05, BAG-01/04 | Предмет 347 зарегистрирован через Storage.Mount. При Q → TryActivate сетка видна, курсор свободен, release=true. Отпускание → Exhale. После M сетка закрыта, release=false, Locked, visible=false. В отдельной серии Esc открыл паузу, после Q и второго Esc busy=false, обзор разрешён. | Удержание Q при открытой сетке сохраняло Hold до отпускания. Смена фокуса ОС и физическая мышь не проверены. |
| HUD-01–03 | На R видны обе панели NativePanels. После смены вернули true. При Alt+T dummy=true, видна панель на 40 HP. Gain, scale, GlareScale, BeatGain, RingGain, InhaleGain принимали 0 / 0,5 / 1 и возвращены к 1. | Менялись поля процесса. Нет проверки всех разрешений, фактической громкости и сохранения ползунков через интерфейс. |
| AIR-03 | Из Hold с полными лёгкими при принудительном isSprinting=true первый Cough на 9,983 с. Следующая фаза Gasp на 19,838 с. Повторного ручного вдоха до отпускания не было. | Проверен таймер с флагом бега. Движение и звук не измерялись. |
| PSY-03, VIS-04 | При заданном Pressure на 20/45/70/88/100% получены Nervous/Afraid/Terrified/Panic/Panic. На 100% пульс 133, Muffling=0,668, narrow=0,979. При 0% Calm, Muffling → 0, narrow → 0,252. | На границе 88% стадия Panic, но Muffling ещё 0 через 0,8 с. Перепроверить с естественным стрессом без перезаписи Pressure между кадрами. |
| VIS-08 | Внесены кровь 0,85, вода 0,84, Fog 0,95, трещины 0,5. Короткое H оставило кровь. Полное H очистило кровь и воду, Fog=0,288, Scuffs=0,5. С одним занятым предметом и двумя руками протирание удалось. Без одной руки с предметом и без обеих рук кровь осталась 0,85. | Локальные условия воспроизведены. Предмет выдан напрямую без установки twoHanded. |
| FLASH-01–03, VIS-01 | Вызов StunExplosion на 0,85 м спереди / сбоку / сзади дал Bleach 0,9575 / 0,5601 / 0,1628. Acoustic=0,9575 и Diplopia=1 во всех трёх случаях. После передней вспышки все три значения вернулись к нулю. Через ShockWave на 21 м оба эффекта 0, на 19 м 0,00175 / 0,016. | Не проверены реальная молния, укрытие, длительность слышимого звона. Coroner сообщил исключение в Prefix при каждом прямом вызове StunExplosion. |
| SHOP-01, EVAC, EXAM | Каталог показывает Medic Bag 60, Scanner 120, Blood Bag 50, Stretcher 75, Epinephrine 45, Basic 40 и Bionic 110. Для выданных носилок 343 два вызова Deploy дали boards=1 → 0. | Нет покупки всего каталога, транспортировки пациента и трёх зон осмотра живого напарника. Учебная панель их не заменяет. |
| EPI-03/07/09 | Предметы 226 и 333. Вторая доза на 169,35 с ещё до завершения посадки. После посадки на 204,35 с переход в Crash, 100 → 80 HP. На 207,06 с 80 HP, осталось 32,318 с, 174 BPM, Bleeding=0. | Один спад здоровья в окне наблюдения, длительность по таймеру 35 с. Нужен отдельный прогон с началом после посадки, низким HP и без F9 до конца истощения. |
| EPI-10/11, VIS-04 | Предметы 338/341/342, завершения в 219,40 / 226,28 / 229,32 с. Пульс 250,5 на третьей дозе. В 234,48 с Arrest=true, Down=true, BPM=0, HP 80 → 40. При повторе через три Inject после установки HP=100 получено 60 HP. | Подтверждены потеря 40 HP и остановка сердца. Спасение напарником открыто. |
| AID-02, PRO-01–06, RIG | Левая нога, Basic 363. TryActivate при кровотечении 2 и 1 не начал лечение. После второго ApplyCare и Bleeding=0 начался Care=Prosthetic. После установки SocketStatus=1, скорость 0,75, без прыжка. Для Bionic 370 после двух перевязок статус 2, скорость 1, прыжок доступен. Видны Basic при взгляде вниз и Bionic в F3. | Отдельный возврат с Bionic через EndGame дал ship=true, HP=100, Blood=1, SocketStatus=0. Остальные стороны, дистанции, наблюдатель и звук открыты. |
| BLD-01–03 | PrintAt(Pool) и восемь SampleSuit с признаком ползания дали Legs=0,793 и Torso=1. При перемещении камеры 180 кадров от первого лица и 180 в F3 без смены ID текстуры −180054. Копия и тело используют LT stained, объект LT suit stain mask отсутствует. Сброс контакта вернул ScavengerPlayerModel. На крупном плане PrintAt(Palm) видны пять пальцев с разделением фаланг и просвет ладони. | На контрольных кадрах нет конфликтующих полигонов. Постоянство ID не доказывает отсутствие мерцания каждого пикселя. Стороны рук, высыхание и полный путь по полу не проверены. |

### Воспроизводимое наблюдение VIS-04

На корабле после посадки очистить стекло, дать три дозы подряд и сравнить изображение до и после Arrest. Перед потерей сознания остаётся светлый серый овал без деталей сцены. При первом замере narrow=0,9998, defocus=0,9796, Bleach=0, Fog=0. При временном GlareScale=0 видимость вернулась даже с Fog=0,995. Масштаб возвращён к 1. При полном обмороке от удара, гипоксии и остановки сердца фон чёрный. Это локализует симптом на переходе, но не доказывает причину в конкретном шейдере.

[До обморока](qa-0.42.1/pre.jpg) · [GlareScale=0](qa-0.42.1/zero.jpg) · [Остановка сердца](qa-0.42.1/black.jpg). Снимки MCP уменьшены до 720×405 из окна 2560×1351.

### Контрольные повторы без перемещения камеры

* **EPI-03/09.** В третьем лобби после landed=true в 700,34 с два прямых Inject со 100 HP. На 726,07 с 100 HP, на 736,16 с 80 HP, Crash=34,17 с, пульс 174. В 762,96 с оставалось 7,46 с спада, в 773,58 с Crash=0, HP=80, Blood=1, Bleeding=0, прыжок и бег доступны. В серии регулярно пополнялся кислород. Отдельно у двух экземпляров Vitals в процессе игры вызваны Inject и Decay с шагом в секунду. Одна доза на 0/50/90/100 с дала 1/0,5/0,1/0. С добавочной дозой на 10 с нагрузка на 10/50/90/100/110 с составила 1,9/1,1/0,3/0,1/0.
* **FLASH-02.** Для FlashTrauma в загруженной DLL на прямой видимости в 19/20 м получено 0,05/0, для молнии в 47/48 м 0,02083/0. При clear=false на 19 м для вспышки Bleach/Acoustic=0,00175/0,016. Это проверка правил, без трассировки реального препятствия.
* **AUD-05, VIS-05.** Сразу при Wake фильтр оставался активным на 480 Гц. При повторном замере через несколько секунд mix=0, LP выключен, значение 20369 Гц, пауза выключена, громкость 0,5. На V зафиксировано одно смыкание с таймером 0,115 с и длительностью между кадрами 0,121 с.
* **Естественное выведение на игроке.** После двух одновременных доз в 700,34 с нагрузка в 747,14 / 781,35 / 792,54 / 801,02 с составила 1,064 / 0,380 / 0,156 / 0. На последнем замере 80 HP, 72 BPM, Toxicity=0. Повторного списания HP не наблюдалось.

### Дополнительные пробы правил в процессе игры

В четвёртом лобби через MCP созданы изолированные экземпляры TraumaState из текущей DLL. Они не проходили обработчики повреждений персонажа, физику, звук и сетевую передачу. Результаты помогают воспроизвести границы и не закрывают самостоятельно проверку И.

| ID | Вход | Получено |
|---|---|---|
| MED-07 | Hit(Wound) с порогом 15, затем Circulate | При 14 HP кровотечения нет. При 15 и 29 HP через 10 с осталось 96,5% крови в покое и 94,75% на бегу. Через 60 с 79% и 68,5%, кровотечение остановилось. При 30 HP через 60 с 49% и 23,5%, степень 2. После потери левой руки через 10 с 88,19% / 83,94%. |
| AID-02/03 | Две раны по 15, 50 с покоя | Два бинта 2 → 1 → 0, давящий 2 → 0. Два переливания 57,5 → 92,5 → 100%. FeltPain 0,4 → 0,1. Повторный приём через 20 с вернул таймер на 45 с, после полных 45 с он обнулился. |
| MOV-02/05 | Падение, удар, шины | Одна нога без шины / с шиной 0,40 / 0,70. Две ноги с 0/1/2 шинами 0,18 / 0,35 / 0,55. Во всех пяти случаях бег, прыжок и флаг Crawling выключены. Capacity при одном / двух переломах рук и после одной шины на двух переломах 2 / 0 / 1. |
| AIR-02/04/05 | Пустые лёгкие, Tick с нажатой Q и отпусканием | За 0,1 / 0,8 / 1,6 с получено 6,25 / 50 / 100%, фаза Exhale с остатком 0,167 / 0,6 / 1,1 с. Старт SpO₂ 76/75/74% с пустыми лёгкими после шага 20 мс дал 75,91% Release / 74,94% Gasp / 73,94% Gasp. Второй случай уже пересёк порог. За 5 с из полных лёгких в покое осталось 72,22%, на бегу 50%. Под водой при полном запасе оба показателя оставались 1 в течение 5 с. Фактический таймер утопления ванильной игры в эту пробу не входил. |

### SYS-03/08, PERF-02–06 · три цикла Experimentation → орбита → меню → лобби

В одном процессе подтверждены четыре последовательных входа в одно тестовое сохранение. После первого возврата при ship=true камера была под полом, локальная позиция (0,02, −1,48, 0,96), disableLookInput=false. В этой сессии диагностика меняла положение камеры, включались F3 и протезы. В двух повторах без этих вмешательств до и после полёта локальная позиция (0, 0, 0), обзор разрешён. Для атрибуции нужен отдельный повтор с F3 и протезом без диагностического перемещения камеры.

| Точка | Активные Canvas | AudioListener | Управляемая память, байты |
|---|---:|---:|---:|
| Лобби 2 до / после | 9 / 9 | 1 / 1 | 152403968 / 165543936 |
| Лобби 3 до / после | 10 / 10 | 1 / 1 | 169328640 / 213393408 |
| Лобби 4 после появления | 11 | 1 | 179920896 |

На орбите после третьего полёта и в следующем лобби соответственно 65/65 AudioSource и 11/11 AudioLowPassFilter. При активном стекле виден один LT helmet glass. Число BeatIndicator выросло с трёх до четырёх, у трёх проверенных корень SickBeats(Clone). Это основание проверить совместимость. Утечка LethalTrauma не доказана. Память измерена без принудительной сборки мусора, с динамически скомпилированными пробами. На луне при передозировке Alt+F3 показал 108 кадров, среднее 18,63 мс, p95 24,29 мс. Длительного сравнения с предыдущей DLL нет.

**VIS-05.** В четвёртом лобби за 121 игровую секунду (8654 кадра) не зарегистрировано ни одного смыкания. Проба автоматически пополняла кислород при LungAir ниже 0,65. В части окна персонаж переместился и открылось меню, поэтому для чистой проверки покоя нужен повтор без меню.

**Журнал.** После выхода в главное меню сохранена копия `%TEMP%/QA2cycles.log` с SHA-256 `5E32039AA919F217F13613E8BEA8403EC6D80A8EF313E452735198376212E08D`. Нет строк ошибок LethalTrauma, HarmonyException или patching exception. Это не чистый лог. Пять NullReferenceException Unity (четыре BrutalCompanyMinus.UI.Start и один IngamePlayerSettings.waitToLoadSettings), 18 сообщений BrutalCompanyMinus о неудачной очистке сетевых объектов, шесть строк Coroner по трём вспышкам. Отдельно 16 сообщений MCP Helper Server, в том числе ранние вызовы меню, ошибки компиляции диагностических классов, неверное имя поля Pressure и обращения во время смены сцены. При поиске отсутствующего компонента мост также сообщил об отсутствующей зависимости ShipInventoryUpdated у SellMyScrap. Покадрового потока исключений не выявлено. Хеши установленной DLL и конфигурации совпали с первым проходом.

### Что остаётся открытым

В PLAN.md 113 строк с меткой И, включая смешанные И/С. Выше перечислены конкретные опыты. Если условие не описано, результат по нему отсутствует. Общие флажки не закрывались по частичным результатам.

* **SRC, SYS, HUD, SAVE.** Чистый профиль с минимальными зависимостями, штатные запуск и смерть с наблюдением, физическая мышь, смена фокуса с удержанием действий, все способы закрытия сумки, пропорции окна и два независимых тестовых слота.
* **MED, AIR, MOV, PSY, AID, BAG, SHOP.** Удары по направлениям, естественные стрессоры, ритм дыхания, вода и запас баллона, слоты с грузом, замер на реальном склоне, полный ассортимент и сохранение содержимого сумок.
* **EVAC, EXAM, BAY, EPI, PRO.** Второй живой игрок для осмотра, переноски и спасения. Отдельно нужны низкое здоровье, полный курс после остановки сердца, все стороны протезирования и проверка дистанций.
* **RIG, BLD, VIS, AUD, FLASH.** Полный набор поз, следов и вариантов освещения, направленный звук, настоящая молния, длительность эффектов, повтор светлого овала на чистом профиле. Отключение Camera Overhaul не проводилось.
* **AI, NET, ECG, PERF, RUN.** ИИ и Mirage, речь и синхронизация, реальные напарники на радаре, позднее подключение, длительная вылазка, контрольная DLL и сквозные прогоны A–F не закрыты.

**Решение.** Итоговая приёмка остаётся открытой. Сначала повторить VIS-04, SYS-03 и PERF-05 в минимальном профиле и выяснить причину завершения первого процесса. Исходный код и версия не менялись.

## Проход 3 · 17 декабря 2026 г. · v0.42.2 Alpha · протокол v20

База — `accd5e010dc0f04904737eaeb5eead87ba69bc6f`. Итоговые исходники — [тег v0.42.2](https://github.com/fudamx/LethalTrauma/tree/v0.42.2). Предыдущие записи выше описывают 0.42.1. Этот раздел уточняет их статус.

### SRC-05–07 и RUN-05

* [Команды сборки](../BUILD.md) и [руководство](GUIDE.md) приведены к release.yml. SDK 8.0.428, locked restore для tests, src и compat. Release для netstandard2.1, 0 предупреждений и 0 ошибок. Версия 0.42.2 в csproj, атрибуте BepInEx, логе и инструкциях. Указания по 0.42.1 сохранены в истории.
* SHA-256 `LethalTrauma.dll` — `68A6A26B184ADE168C6FA109696EA7B1819827E4E4BFF90EFEE495E104585896`. Совпали Release с GameLibs.Steam 81.0.5-ngd.0, чистая выгрузка индекса в другой каталог с LF, её Rebuild с реальным Managed, единственная установленная DLL в BepInEx/plugins/LethalTrauma. В логе есть `Lethal Trauma 0.42.2 loaded.` Зафиксированы SDK, PathMap и Deterministic. Из Release исключены зависимые от путей отладочные данные и ревизия рабочего дерева. Хеш относится к локальным измерениям.
* Полный compat на установленной игре проверил 65 обработчиков, 159 привязок к 99 уникальным целям Harmony и отдельный RPC. Всего 100 методов, 0 ошибок. Проверка читает метаданные скомпилированного мода, включая динамические перечислители целей, и сверяет места вставки транспайлеров с IL. В Jump_performed и PlayerHitGroundEffects нет чтений carryWeight, в Update, LateUpdate и UpdateWeightCounter их 5, 1 и 1. Вариант CI с `--metadata-only` прошёл, без проверки тел методов. Покрытие ограничено проверенной версией игры.
* `dotnet run --project tests -c Release --no-restore` дал **1779 checks passed** в обычном порядке и при `LT_REVERSE=1` (инвертированы группы PassThree). С `LT_BENCH=1` также 1779. В первом проходе до добавления проверок было 1138.

| Тесты | Что проверяют |
|---|---|
| PassOne, PassThree.Timing | Нулевой шаг не расходует ресурсы и не сбрасывает событие вдоха. На 30/60/144 кадрах/с сравниваются задержка, кровообращение, кашель и 32 события одышки. При переносе остатка времени больше нет потери доли шага. |
| PassThree.Breathing, Run | Рефлекторный вдох при 76/75/74% даёт 0/0/1. Ритм 249/250/251 и 699/700/701 сотых секунды, соседи на 14,99/15/15,01 м, дистанция помощи 2,19/2,20/2,21 м. Геометрию препятствий такие тесты не проверяют. |
| PassThree.Injuries, Movement | Источники и исключения травм, повтор, сброс, границы кровотечения и бессознательного состояния, шины, матрица уклонов, обычная и нечисловая высота, 101 точка затемнения. В Program дополнительно проверен прозрачный центр при предельном конденсате. |
| PassThree.MedicineAndFittings, EquipmentAndMonitor | Внешнее и внутреннее кровотечение, повтор помощи и окончание обезболивания, протезы, цены и названия, полная сумка и индексы за границами, заряды койки, знак ЭКГ, резерв, боль и дозы. |
| PassOne и PassThree.Sessions | Размеры пакетов, задержка ответа, повтор лечения, старое и новое подтверждение, отключение, новый NetworkManager, истечение Eyes и Active. |

### SYS-03, VIS-02, VIS-04, EPI-10 · повтор в игре

BepInEx MCP, локальный LAN-хост, build 10031, профиль `LTQA422_1797442402162`, SoloKeys=true, без клиентов, 2560×1440. Снимки из конца кадра уменьшены в игре до 720×405. Для воспроизведения вызвана игровая логика трёх доз подряд на орбите. Урон HP, покупку и анимацию инъектора этот опыт не подтверждает.

| Этап | Наблюдение |
|---|---|
| [До уколов](qa-0.42.2/baseline.jpg) | SpO₂ 100%, Darkness 0. |
| [Начало приступа](qa-0.42.2/surge.jpg) | Третья стадия, SpO₂ 81,6%, сила периферийной маски 0,9997. Видны табличка и дверь. |
| [Поздняя гипоксия](qa-0.42.2/late.jpg) | SpO₂ 26,1%, Darkness 0. Серый овал из [предыдущего прогона](qa-0.42.1/pre.jpg) не воспроизвёлся. Убраны полноэкранное размытие и изменение контраста, у чёрной маски нулевая альфа в центре. Область внутреннего конденсата опущена ниже прицела. |
| [Обморок](qa-0.42.2/black.jpg) | Down=true, Darkness=1, чёрный фон с надписью UNCONSCIOUS. После сброса F9 вернулись Darkness=0 и SpO₂ 100%. |
| [Ползание](qa-0.42.2/crawl.jpg) | После N за 90 кадров минимум 0,4449997 м над опорной точкой игрока. При приступе за 90 кадров минимум 2,359899 м. Ни одного кадра ниже 0,15 м. |

Дополнительно временный компонент через MCP сместил gameplayCamera на −1,42 м относительно игрока в LateUpdate до LatePoseDriver. На WaitForEndOfFrame высота составила +0,1509995 м. Прямой вызов ограничителя дал ту же высоту и изменение угла 0°. Запас 1 мм компенсирует округление при переводе координат. Проверено ограничение относительно transform игрока. Реальный склон и совместное действие всех сторонних модов камеры остаются отдельными сценариями.

### PERF-01/02, SYS-07 · критические участки

| Место и частота | Вывод и изменения |
|---|---|
| Plugin.Update, каждый кадр | Восстановление смещений до анимации. При утрате сети, смене лобби или менеджера закрываются сессия, представления, телеметрия, эффекты и хранилище. Без готовой сети дальнейшая обработка пропускается. Кешированы подписи клавиш. Отдельного FixedUpdate у мода нет. |
| LatePoseDriver, Rig, Native | В конце LateUpdate после поз и камеры выполняется ограничение высоты живого владельца, в том числе при CameraMotion=0. Перебор костей и массивы треугольников нужны при привязке и смене повреждений. Списки для видимых частей переиспользуются. При движении с опорой выполняется запрос нормали пола, при нулевом вводе он пропускается. Остаются лучи прицеливания и пересчёт поз активных участников. |
| Atmosphere, Visor | Пространственный опрос 5 Гц. Яркость до 12 Гц, проба 12×8, 48 отсчётов, один активный запрос. Делегат кешируется на поколение, старый ответ отбрасывается. При нулевом шаге нет SmoothDamp. Диагностика по флагу до 4 Гц, подпись дисплея обновляется по изменению. Glare=0 отключает силу эффекта, измерение света остаётся для стресса. |
| Stains, WeatherGlass, Effects | Поиск Renderer при изменении числа сцен, маска костюма обновляется по загрязнению. Временные Mesh уничтожаются в finally, при очистке освобождаются материалы, текстуры, композиция крови и предыдущий кадр двоения. Восстанавливается активная цель рендера. Собственный low-pass сбрасывается до 22000 Гц и отключается, исходные параметры чужого фильтра восстанавливаются. |
| Контакты и интерфейс | Рефлексия выбора целей при установке Harmony. Сохраняются затраты на массивы аргументов обработчиков событий, строки подсказок, IMGUI и редкие перестроения мешей. В основных кадровых циклах не обнаружена необходимость материализовать LINQ-запрос каждый кадр. |

Синтетический LT_BENCH, вторые 3000 проходов — 99,58 мс для 7998 вершин, 52,06 мс для 1856 используемых. В обоих измерениях 0 выделенных байт в цикле. Это проверка вычислений на CPU. Длительное измерение памяти Unity и источников SickBeats(Clone) остаётся открытым.

### NET-01–09 · карта протокола

Клиент отправляет запрос хосту. Для локального игрока хост вызывает тот же обработчик напрямую. За автора запроса принимается отправитель. Состояние, которое распространяет сервер, применяется локально и передаётся по v20. Длины пакетов остались 68/69/11/15 байт.

| Op | Направление и условие | Результат и отказ |
|---|---|---|
| Status, Stain, Inhale | Участник → хост → наблюдатели. Состояние, активный костюм, допустимое дыхание | Обновление снимка, объединение пятен, ограничение частоты дыхательных событий. Некорректное событие пропускается. |
| Begin, Complete, CancelAid | Медик → хост. Пациент, предмет, время, дистанция и состояние должны подходить | Начало, однократное лечение либо отмена. Несовпадение при завершении отклоняется. |
| Convert, Move, Take, Drop, Pickup | Владелец → хост. Проверяются сумка, слот, наличие или доступность предмета | Обновление содержимого, выдача или подбор. При отказе Rejected или истечение ожидания. |
| Lift, Release, Connect, FreeWeb, RescueAction | Игрок → хост. Участники, роль, груз, оборудование или доступность спасения | Переноска, изменение соединения или освобождение. Недопустимое действие отклоняется или игнорируется. |
| Inventory, Treated, Spawn, Taken, Rejected | Хост → участники или адресат. Подтверждение операции | Применение состояния и завершение соответствующего ожидания. Повторные ненулевые номера подтверждений отбрасываются. |
| Part, CarryState, Motion, Trace, MaskedCut, Circuit | Хост → участники. Состояние или событие мира | Обновление модели, поз, следов или дыхательного контура. Клиентские запросы этих типов игнорируются. |

В свободном слове Detail.High у шести операций передаётся номер запроса. Для старого v20 с нулевым номером сохранён прежний путь без сопоставления ответов. Рекомендованы одинаковые версии. У сознательного игрока Eyes сохраняется ровно до 0,6 с, Active до 3 с включительно. Удаляются сведения об отключившемся участнике, незавершённое лечение, привязки носилок и баллонов. Обработчики снимаются при закрытии. FakeNet проверяет смену менеджера и повторную привязку. В игре подтверждён выход хоста в меню. Задержки сети, подключение второго клиента и конкурирующие действия медиков остаются для сетевого прохода.

### Совместимость и решение

В обработке контактов и вспышек добавлены проверки существования объектов и конечности входных значений. Вложенная обработка травм восстанавливает предыдущее состояние в finally. Мод не вызывает StunExplosion для имитации вспышки. Прямой диагностический вызов из прохода 2 с ошибкой Coroner не повторялся. Естественное событие с Coroner требует отдельной проверки.

В последнем игровом журнале одна ошибка при входе — `Keyboard.FindKeyOnCurrentKeyboardLayout → BrutalCompanyMinus.UI.Start`. В этом стеке нет LethalTrauma. Ошибок Harmony и повторяющихся исключений LethalTrauma в прогоне не обнаружено. Сторонние сборки не правились. Причина завершения первого процесса из прохода 2 не установлена.

**Решение по патчу.** Регрессии затемнения и нижнего ограничения камеры в проверенных условиях закрыты. Для полной приёмки остаются сценарии из раздела «Что остаётся открытым» выше, включая отдельный чистый профиль, испытания на склоне, сетевую игру и длительное профилирование. Тесты правил не заменяют эти сценарии.
