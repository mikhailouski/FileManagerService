using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FileManagerService;

public class FileManagementService : BackgroundService
{
    private readonly ILogger<FileManagementService> _logger;
    private readonly FileManagerSettings _settings;
    private readonly string _metadataFilePath;
    private readonly ConcurrentDictionary<string, DateTime> _fileTracking = new();
    private readonly object _lock = new();

    public FileManagementService(
        ILogger<FileManagementService> logger,
        IOptions<FileManagerSettings> settings)
    {
        _logger = logger;
        _settings = settings.Value;
        _metadataFilePath = Path.Combine(_settings.ArchivePath, "file_tracking.json");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Служба управления файлами запущена");
        _logger.LogInformation("Исходный каталог: {SourcePath}", _settings.SourcePath);
        _logger.LogInformation("Архивный каталог: {ArchivePath}", _settings.ArchivePath);
        _logger.LogInformation("Задержка перемещения: {MoveDelayHours} ч.", _settings.MoveDelayHours);
        _logger.LogInformation("Срок хранения в архиве: {RetentionDays} сут.", _settings.RetentionDays);

        EnsureDirectoriesExist();
        LoadMetadata();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessFilesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при обработке файлов");
            }

            await Task.Delay(TimeSpan.FromSeconds(_settings.PollingIntervalSeconds), stoppingToken);
        }

        _logger.LogInformation("Служба управления файлами остановлена");
        SaveMetadata();
    }

    private void EnsureDirectoriesExist()
    {
        try
        {
            if (!Directory.Exists(_settings.SourcePath))
            {
                Directory.CreateDirectory(_settings.SourcePath);
                _logger.LogInformation("Создан исходный каталог: {Path}", _settings.SourcePath);
            }

            if (!Directory.Exists(_settings.ArchivePath))
            {
                Directory.CreateDirectory(_settings.ArchivePath);
                _logger.LogInformation("Создан архивный каталог: {Path}", _settings.ArchivePath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при создании каталогов");
            throw;
        }
    }

    private void LoadMetadata()
    {
        if (!File.Exists(_metadataFilePath))
        {
            _logger.LogInformation("Файл метаданных не найден, начинаем отслеживание с нуля");
            return;
        }

        try
        {
            var json = File.ReadAllText(_metadataFilePath);
            var metadata = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(json);
            
            if (metadata != null)
            {
                foreach (var kvp in metadata)
                {
                    _fileTracking[kvp.Key] = kvp.Value;
                }
                _logger.LogInformation("Загружено {Count} записей метаданных", _fileTracking.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось загрузить метаданные, начинаем с нуля");
        }
    }

    private void SaveMetadata()
    {
        try
        {
            lock (_lock)
            {
                var json = JsonSerializer.Serialize(_fileTracking.ToDictionary(k => k.Key, v => v.Value));
                File.WriteAllText(_metadataFilePath, json);
                _logger.LogDebug("Метаданные сохранены ({Count} записей)", _fileTracking.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при сохранении метаданных");
        }
    }

    private async Task ProcessFilesAsync(CancellationToken stoppingToken)
    {
        await Task.Run(() =>
        {
            ScanSourceDirectory();
            MoveFilesToArchive();
            DeleteExpiredFiles();
            SaveMetadata();
        }, stoppingToken);
    }

    private void ScanSourceDirectory()
    {
        if (!Directory.Exists(_settings.SourcePath))
            return;

        try
        {
            var departmentDirs = Directory.GetDirectories(_settings.SourcePath);

            foreach (var deptDir in departmentDirs)
            {
                var dirName = Path.GetFileName(deptDir);

                // Сканируем файлы в корне подразделения
                var files = Directory.GetFiles(deptDir);
                foreach (var filePath in files)
                {
                    if (!_fileTracking.ContainsKey(filePath))
                    {
                        _fileTracking[filePath] = DateTime.Now;
                        _logger.LogDebug("Новый файл обнаружен: {FilePath} (время: {Time})",
                            filePath, _fileTracking[filePath]);
                    }
                }

                // Сканируем папки первого уровня в подразделении
                var subdirectories = Directory.GetDirectories(deptDir);
                foreach (var subDir in subdirectories)
                {
                    if (!_fileTracking.ContainsKey(subDir))
                    {
                        _fileTracking[subDir] = DateTime.Now;
                        _logger.LogDebug("Новая папка обнаружена: {DirPath} (время: {Time})",
                            subDir, _fileTracking[subDir]);
                    }
                }
            }

            // Удаляем из отслеживания элементы (файлы и папки), которые больше не существуют
            var existingFiles = Directory.GetFiles(_settings.SourcePath, "*.*", SearchOption.AllDirectories);
            var existingDirs = Directory.GetDirectories(_settings.SourcePath, "*", SearchOption.AllDirectories);
            var toRemove = _fileTracking.Keys
                .Where(k => !existingFiles.Contains(k) && !existingDirs.Contains(k))
                .ToList();

            foreach (var key in toRemove)
            {
                _fileTracking.TryRemove(key, out _);
                _logger.LogDebug("Элемент удалён из отслеживания: {Path}", key);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при сканировании исходного каталога");
        }
    }

    private void MoveFilesToArchive()
    {
        _logger.LogDebug("Начало обработки файлов и папок для перемещения в архив");

        if (!Directory.Exists(_settings.SourcePath))
            return;

        var moveThreshold = DateTime.Now.AddHours(-_settings.MoveDelayHours);
        // Папка с текущей датой, в которую перемещаются элементы (например 20260818).
        // Вычисляется один раз за цикл, чтобы все элементы попали в одну папку даже при переходе через полночь.
        var dateFolder = DateTime.Now.ToString("yyyyMMdd");
        var itemsToMove = new List<(string SourcePath, string DestPath, string TrackingKey, bool IsDirectory)>();

        try
        {
            // Находим элементы (файлы и папки), которые нужно переместить
            foreach (var kvp in _fileTracking.ToList())
            {
                var itemPath = kvp.Key;
                var placedTime = kvp.Value;

                bool isDirectory = Directory.Exists(itemPath);
                bool isFile = File.Exists(itemPath);

                if (!isDirectory && !isFile)
                    continue;

                if (placedTime <= moveThreshold)
                {
                    var parentDir = Path.GetDirectoryName(itemPath);
                    if (parentDir == null) continue;

                    // Получаем имя подразделения (папка, в которой находится элемент)
                    var deptDir = isDirectory
                        ? parentDir  // Для папки - её родитель это папка подразделения
                        : parentDir; // Для файла - его директория это папка подразделения

                    var dirName = Path.GetFileName(deptDir);
                    // Целевой каталог: Обменcopy\дата\подразделение\элемент
                    var destDir = Path.Combine(_settings.ArchivePath, dateFolder, dirName);
                    var itemName = Path.GetFileName(itemPath);
                    var destPath = Path.Combine(destDir, itemName);

                    // Если элемент с таким именем уже существует, добавляем timestamp
                    if (File.Exists(destPath) || Directory.Exists(destPath))
                    {
                        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
                        if (isDirectory)
                        {
                            destPath = Path.Combine(destDir, $"{itemName}_{timestamp}");
                        }
                        else
                        {
                            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(itemName);
                            var extension = Path.GetExtension(itemName);
                            destPath = Path.Combine(destDir, $"{fileNameWithoutExt}_{timestamp}{extension}");
                        }
                    }

                    itemsToMove.Add((itemPath, destPath, kvp.Key, isDirectory));
                }
            }

            // Перемещаем элементы (папки и файлы)
            foreach (var (sourcePath, destPath, trackingKey, isDirectory) in itemsToMove)
            {
                try
                {
                    var destDir = Path.GetDirectoryName(destPath);
                    if (destDir != null && !Directory.Exists(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                        _logger.LogDebug("Создан каталог в архиве: {Path}", destDir);
                    }

                    if (isDirectory)
                    {
                        Directory.Move(sourcePath, destPath);
                        _logger.LogInformation("Папка перемещена в архив: {Source} -> {Dest}", sourcePath, destPath);
                    }
                    else
                    {
                        File.Move(sourcePath, destPath);
                        _logger.LogInformation("Файл перемещен в архив: {Source} -> {Dest}", sourcePath, destPath);
                    }

                    // Обновляем отслеживание: удаляем старый ключ, добавляем новый с путем в архиве
                    _fileTracking.TryRemove(trackingKey, out _);
                    _fileTracking[destPath] = DateTime.Now;
                }
                catch (IOException ex)
                {
                    _logger.LogWarning(ex, "Не удалось переместить элемент (возможно, используется): {Path}", sourcePath);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при перемещении элемента: {Path}", sourcePath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при обработке элементов для перемещения");
        }
    }

    private void DeleteExpiredFiles()
    {
        _logger.LogDebug("Начало обработки файлов и папок для удаления");

        if (!Directory.Exists(_settings.ArchivePath))
            return;

        var deleteThreshold = DateTime.Now.AddDays(-_settings.RetentionDays);
        var itemsToDelete = new List<(string Path, bool IsDirectory)>();

        try
        {
            // Находим элементы (файлы и папки), которые нужно удалить
            foreach (var kvp in _fileTracking.ToList())
            {
                var itemPath = kvp.Key;
                var placedTime = kvp.Value;

                // Пропускаем элементы не в архиве
                if (!itemPath.StartsWith(_settings.ArchivePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                // Пропускаем файл метаданных
                if (itemPath.Equals(_metadataFilePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isDirectory = Directory.Exists(itemPath);
                bool isFile = File.Exists(itemPath);

                if (!isDirectory && !isFile)
                    continue;

                if (placedTime <= deleteThreshold)
                {
                    itemsToDelete.Add((itemPath, isDirectory));
                }
            }

            // Удаляем элементы (папки и файлы)
            foreach (var (itemPath, isDirectory) in itemsToDelete)
            {
                try
                {
                    if (isDirectory)
                    {
                        Directory.Delete(itemPath, true);
                        _logger.LogInformation("Папка удалена по истечении срока хранения: {Path}", itemPath);
                    }
                    else
                    {
                        File.Delete(itemPath);
                        _logger.LogInformation("Файл удален по истечении срока хранения: {Path}", itemPath);
                    }

                    _fileTracking.TryRemove(itemPath, out _);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при удалении элемента: {Path}", itemPath);
                }
            }

            // Удаляем пустые каталоги в архиве (папки дат и папки подразделений внутри них)
            DeleteEmptyDirectories(_settings.ArchivePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при обработке элементов для удаления");
        }
    }

    private void DeleteEmptyDirectories(string rootPath)
    {
        try
        {
            if (!Directory.Exists(rootPath))
                return;

            // Сначала рекурсивно обрабатываем дочерние каталоги (самые глубокие)
            foreach (var dir in Directory.GetDirectories(rootPath))
            {
                DeleteEmptyDirectories(dir);
            }

            // Затем удаляем текущий каталог, если он пуст (и не является корнем архива)
            if (!rootPath.Equals(_settings.ArchivePath, StringComparison.OrdinalIgnoreCase) &&
                !Directory.GetFiles(rootPath).Any() &&
                !Directory.GetDirectories(rootPath).Any())
            {
                Directory.Delete(rootPath);
                _logger.LogDebug("Удален пустой каталог: {Path}", rootPath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось удалить пустой каталог: {Path}", rootPath);
        }
    }
}
