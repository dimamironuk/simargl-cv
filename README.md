# SIMARGL

Unity-проєкт розташований у `SimarglSim`. У `training/media_tools` є незалежні утиліти інвентаризації та резервування медіафайлів. Вони не запускають моделі.

Для Git Bash див. [перевірку дисків та медіатеки у Windows](docs/MAINTENANCE.md#git-bash).

## Встановлення у Windows

Для редактора потрібна Unity 2022.3.62f1. Для медіатеки використано Python 3.13 x64. Виконайте в PowerShell з кореня репозиторію.

```powershell
Set-Location training
New-Item -ItemType Directory -Force pip-temp,pip-cache | Out-Null
$env:TEMP = (Resolve-Path pip-temp).Path
$env:TMP = $env:TEMP
$env:PIP_CACHE_DIR = (Resolve-Path pip-cache).Path
py -3.13 -m venv .media-env
$python = '.\.media-env\Scripts\python.exe'
& $python -m pip install --only-binary=:all: --require-hashes -r requirements-media.txt
& $python -m pip check
& $python -m media_tools init
& $python -m unittest discover -s tests -v
```

Для повторного встановлення на цій машині можна додати до команди встановлення `--no-index --find-links pip-temp/media-wheels`. Контрольні суми зафіксовані для чотирьох локально перевірених Windows wheels. Основне середовище `venv` залишається окремим.

## Щоденна робота

1. Покладіть файли у `training/storage/inbox`. Команда `init` створює підпапки `images`, `video` та `metadata`.
2. У Unity відкрийте **SIMARGL → Media Inventory** і натисніть **Перевірити файли**. Закриття вікна скасовує активну перевірку.
3. Або виконайте `& $python -m media_tools scan` із папки `training`. Шлях до HTML буде у виводі. Налаштування шляхів і мініатюр зберігаються в `media.toml`.

Докладніше про [резервування, формати звітів, перевірку світу та усунення помилок](docs/MAINTENANCE.md).
