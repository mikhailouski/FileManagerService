# Служба управления файлами обмена (FileManagerService)

## Назначение
Служба автоматически управляет файлами в каталогах подразделений:
- **Перемещение в архив**: файлы из `D:\Data\U\Обмен\<подразделение>` перемещаются в `D:\Data\U\Obmencopy\<подразделение>` через 1 час после последнего изменения
- **Удаление из архива**: файлы удаляются из архива через 7 суток после перемещения

## Требования
- Windows Server 2022 или новее
- .NET 10.0 Runtime

## Установка

### Вариант 1: Использование скрипта развёртывания (рекомендуется)

```bash
cd c:\Projects\storage\FileManagerService
cmd /c deploy.bat
```

Скрипт автоматически скопирует все файлы в `C:\Services\FileManagerService`.

### Вариант 2: Вручную

1. **Соберите проект**:
   ```bash
   cd c:\Projects\storage\FileManagerService
   dotnet build --configuration Release
   ```

2. **Скопируйте файлы службы** в целевую папку:
   ```bash
   mkdir C:\Services\FileManagerService
   xcopy /E /I /Y bin\Release\net10.0-windows\* C:\Services\FileManagerService\
   copy appsettings.json C:\Services\FileManagerService\
   copy install.bat C:\Services\FileManagerService\
   copy uninstall.bat C:\Services\FileManagerService\
   ```

3. **Запустите установку от имени администратора** (через cmd):
   ```bash
   cd C:\Services\FileManagerService
   cmd /c install.bat
   ```

**Важно:** Скрипты необходимо запускать через `cmd /c`, а не из PowerShell.

## Настройка

Отредактируйте `appsettings.json`:

| Параметр | Описание | По умолчанию |
|----------|----------|--------------|
| `SourcePath` | Исходный каталог с подразделениями | `D:\Data\U\Обмен` |
| `ArchivePath` | Архивный каталог | `D:\Data\U\Obmencopy` |
| `MoveDelayHours` | Задержка перед перемещением (часы) | `1` |
| `RetentionDays` | Срок хранения в архиве (дни) | `7` |
| `PollingIntervalSeconds` | Интервал проверки (секунды) | `300` |

## Управление службой

```bash
# Запуск
sc start FileManagerService

# Остановка
sc stop FileManagerService

# Статус
sc query FileManagerService

# Удаление службы
uninstall.bat
```

## Логи

Логи сохраняются в:
- `D:\Data\Obmencopy\logs\service_YYYYMMDD.log` — ежедневные логи
- Консольный вывод службы (при запуске через sc start)

## Отладка

### Запуск в интерактивном режиме

Для отладки можно запустить службу в консольном режиме:

```bash
cd C:\Services\FileManagerService
FileManagerService.exe
```

### Просмотр событий Windows

Служба записывает критические ошибки в журнал событий Windows:
1. Откройте **Просмотр событий** (eventvwr.msc)
2. Перейдите в **Журналы Windows → Приложение**
3. Ищите события от источника **FileManagerService**

### Частые проблемы

**Ошибка 1053: Служба не ответила на запрос своевременно**
- Проверьте, что .NET 10.0 Runtime установлен: `dotnet --version`
- Проверьте права доступа к каталогам D:\Data\U\Обмен и D:\Data\U\Obmencopy
- Запустите службу в интерактивном режиме для просмотра ошибок

**Файлы не перемещаются**
- Проверьте логи в D:\Data\U\Obmencopy\logs\
- Убедитесь, что файлы старше 1 часа (проверяется по LastWriteTime)
- Проверьте, что файлы не используются другими процессами

## Права доступа

Учетная запись, от которой запускается служба (Local System по умолчанию), должна иметь:
- Полный доступ к `D:\Data\U\Обмен`
- Полный доступ к `D:\Data\U\Obmencopy`

## Примечания

- **Отслеживание времени**: служба запоминает время помещения файла в каталог, а не использует время изменения файла
- **Файл метаданных**: информация об отслеживании хранится в `D:\Data\U\Obmencopy\file_tracking.json`
- Служба пропускает файлы, которые в данный момент используются другими процессами
- При конфликте имен в архиве к имени файла добавляется timestamp
- Пустые каталоги подразделений в архиве автоматически удаляются
- При перезапуске службы история отслеживания сохраняется
