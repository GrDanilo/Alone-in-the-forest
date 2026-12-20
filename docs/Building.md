# Запуск, тесты и сборка для Windows

[Обзор проекта](../README.md) · [Участие в разработке](../CONTRIBUTING.md) · [Сцены](Architecture.md)

## Чистая рабочая копия

1. Установите Unity **6000.2.6f2** согласно [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt). В Unity Hub добавьте Windows Build Support (IL2CPP). Для нативной компиляции на Windows нужны инструменты Visual C++ для x64 и Windows SDK. Проверьте компонент разработки классических приложений на C++ в Visual Studio Installer.
2. Добавьте в Hub каталог, где вместе лежат `Assets`, `Packages`, `ProjectSettings` и `docs`. Вложенная папка `Assets`, файл решения IDE и папка готовой игры не являются корнем проекта.
3. Дождитесь восстановления зависимостей и компиляции. Первому импорту могут понадобиться сеть и доступ к реестру пакетов Unity. Пакеты перечислены в [manifest.json](../Packages/manifest.json), разрешённые версии — в [packages-lock.json](../Packages/packages-lock.json).
4. Выберите профиль сборки Windows, архитектуру x86-64 и IL2CPP. Проверьте [порядок сцен](../ProjectSettings/EditorBuildSettings.asset). В настройках ввода используется Input System, для Standalone выбран OpenXR.
5. Откройте [Menu](../Assets/Scenes/Menu.unity) и включите Play. Проверьте на мониторе кнопки «Тест связи», «Начать», «Редактор карт». В меню шлем может показывать тёмный фон. При отсутствии аудиоустройств можно работать с редактором.

| Подсистема | Зависимости этой ревизии |
| --- | --- |
| Рендеринг | Universal RP 17.2.0 |
| Управление | Input System 1.14.2, XR Interaction Toolkit 3.2.1 |
| Шлем | XR Management 4.5.1, OpenXR 1.15.1, XR Hands 1.6.1 |
| Описания карт | com.unity.nuget.newtonsoft-json 3.2.1 |
| Звук и файлы | Windows WinMM, comdlg32, user32 |

Профиль для PC VR рассчитан на приложение, запущенное на компьютере. Наличие Android-пакетов в проекте само по себе не даёт готовой автономной сборки для шлема. См. [VR.md](VR.md) и [Phone.md](Phone.md).

## Проверки в Editor

Выйдите из Play Mode и сохраните свою работу. Откройте **Tools → Forest → Проверить редактор карт**. Метод [MapChecks.Run](../Assets/Maps/Editor/MapChecks.cs) сначала вызывает [PhoneChecks.Run](../Assets/_A%20my/PhoneSystem/Editor/PhoneChecks.cs). Только для телефона есть **Tools → Forest → Проверить систему связи**. Успешные проверки печатают `PASS`, сбой прерывает выполнение исключением.

**«Подготовить каталог и сцену карт»** запускает [MapAssets.Generate](../Assets/Maps/Editor/MapAssets.cs). Команда записывает материалы, префабы, каталог и сцену `CustomMap`. В репозитории эти ресурсы уже есть. Перед намеренной регенерацией проверьте пути к ассетам, сохраните исходное состояние и просмотрите получившийся diff.

В **Window → General → Test Runner → PlayMode** запустите [MapPlayTests](../Assets/Maps/Tests/MapPlayTests.cs). Это отдельный набор, он не запускается из `MapChecks.Build`.

| Тест | Проверяемый сценарий |
| --- | --- |
| `GenerateAndEditRecipe` | Ошибка JSON, возврат к черновику, генерация, РПСР, кисть и отмена |
| `EditAndTrain` | Редактирование, запуск пользовательской сцены, время, заряд и зоны |
| `SceneryAndWater` | Размещение моделей, коллайдеры, вода, окружение и средства спасателя |
| `DarkSkyAndGround` | Темнота неба и земли при выключенном освещении |
| `HandsetFollowsBothHands` | Положение телефона при захвате каждой рукой |
| `TrackRoute` | Запись и завершение трека |

Тестовая сборка [ForestMapTests](../Assets/Maps/Tests/ForestMapTests.asmdef) обращается к `Assembly-CSharp` по именам через reflection. Переименование полей, методов или пространства имён может сломать тест только при выполнении. Проверьте строки в `Game`, `Get`, `Set` и `Call`.

## Командная строка

Ниже приведены команды для PowerShell из корня проекта с установленной Unity CLI (`unity.exe`). Они используют отдельный процесс Editor. Закройте именно эту копию проекта, предварительно сохранив работу, либо используйте отдельное рабочее дерево. Для проверки незакоммиченных изменений перенесите в него соответствующие файлы вместе с `.meta` и `docs`. Не копируйте `Library`, `Temp` и `Builds`.

```powershell
$project = (Get-Location).Path
$logs = (New-Item -ItemType Directory -Force -Path ./Logs).FullName

unity run "$project" --timeout 1200 --log-file "$logs/check.log" -- -executeMethod MapChecks.Run
if ($LASTEXITCODE -ne 0) { throw "Сбой MapChecks.Run" }

unity test "$project" --mode PlayMode --filter MapPlayTests --timeout 1200 --output "$logs/play.xml" -- -logFile "$logs/play.log"
if ($LASTEXITCODE -ne 0) { throw "Сбой Play Mode" }
```

Сверьте имена и результаты в `Logs/play.xml`. Для проверки изображений и материалов нужен графический контекст. Не добавляйте `-nographics` к этим тестам. Не передавайте `-quit` и `-batchmode` через `unity run`, CLI управляет ими сама.

### Сборка

```powershell
unity run "$PWD" --timeout 3600 --log-file "$PWD/Logs/build.log" -- -executeMethod MapChecks.Build
if ($LASTEXITCODE -ne 0) { throw "Сборка не завершена" }
```

`MapChecks.Build` выполняет проверки, берёт все включённые сцены по порядку и вызывает `BuildPipeline.BuildPlayer` с `StandaloneWindows64`. Результат записывается в `Builds/Windows/Forest.exe`. Существующая сборка по этому пути может измениться. В Editor также можно собрать Windows через Build Profiles, но это не вызывает `MapChecks.Run` автоматически.

[RecipeGuide.CopyGuide](../Assets/Maps/Editor/RecipeGuide.cs) копирует [инструкцию](AITF_AI_Guide.txt) в `docs/AITF_AI_Guide.txt` рядом с EXE. Включайте в архив папку игры целиком, включая данные, библиотеки, плагины и `docs`. Каталоги с пометками `DoNotShip` или `DontShip` оставляйте у разработчика. В чистой распакованной копии проверьте открытие меню, сохранение инструкции, генерацию, импорт и тренировку. Корневой `Builds/` исключён из Git.

## Диагностика

| Наблюдение | Первое действие |
| --- | --- |
| Вместо леса при запуске `CustomMap` появляется меню | Начните из библиотеки. Проверить `Training.pending` можно до вызова `Training.Enter` |
| Нет ассетов или видны розовые материалы | Проверьте GUID, `Resources`, загрузку URP и первую ошибку импорта. Не пересоздавайте каталог вслепую |
| В редакторе проект работает, а в копии не собирается | Сверьте версии пакетов, путь `docs/AITF_AI_Guide.txt` и модули IL2CPP |
| Ноль выполненных тестов | Проверьте режим PlayMode, фильтр, ошибки компиляции и наличие `ForestMapTests.asmdef` |
| Шлем не инициализируется | Проверьте доступность OpenXR runtime и подключение до запуска. Тесты редактора не доказывают работу трекинга |
| В другой сборке пустая библиотека | Сравните `companyName` и `productName` в [ProjectSettings.asset](../ProjectSettings/ProjectSettings.asset). Они влияют на каталог данных. Используйте экспорт и импорт карт |

В Windows журнал Editor обычно доступен в `%LOCALAPPDATA%\Unity\Editor\Editor.log`. У приложения ищите `Player.log` и `Maps` в `%USERPROFILE%\AppData\LocalLow\<companyName>\<productName>`. Точный путь к данным выводит `Application.persistentDataPath`. Не удаляйте этот каталог при диагностике.
