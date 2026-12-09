namespace FoxideDisk
{
    public static partial class L
    {
        static readonly string[] EnHardware =
        {
            "Максимум: процессор или видеокарта", "Maximum: processor or graphics card",
            "Вентилятор сейчас недоступен — им управляет плата.", "The fan is not available right now — the board controls it.",
            "Датчик температуры не читается — вентилятор на 100 %.", "The temperature sensor cannot be read — the fan runs at 100 %.",
            "Автоматически", "Automatic",
            "Постоянная скорость", "Fixed speed",
            "По температуре", "By temperature",
            "Не ниже", "Not below",
            "Перетаскивайте точки мышью. Двойной щелчок по графику — новая точка, по точке (или правая кнопка) — удалить. Пунктир — текущая температура.", "Drag the points with the mouse. Double-click the chart to add a point; double-click a point (or right-click it) to remove it. The dashed line is the current temperature.",
            "Тихая", "Quiet",
            "Сбалансированная", "Balanced",
            "Холодная", "Cool",
            "Ручное управление вентилятором", "Manual fan control",
            "Программа будет сама задавать скорость этого вентилятора, пока она открыта (в том числе свёрнута в трей). При выходе вентилятор вернётся под управление платы. Слишком низкая скорость под нагрузкой может привести к перегреву. Продолжить?", "The program will set the speed of this fan while it is open (including when minimized to the tray). On exit the fan goes back under the board's control. Too low a speed under load can lead to overheating. Continue?",
            "Постоянная скорость и кривые действуют, пока программа открыта (в том числе свёрнута в трей); при выходе вентиляторы возвращаются под управление платы. По кривой программа каждые 4 секунды читает датчик: разгон быстрый (до +20 % за шаг), сброс плавный (−4 % за шаг), остывание меньше чем на 3 °C обороты не снижает. Если датчик перестал читаться — 100 %. Настройки сохраняются.", "Fixed speeds and curves work while the program is open (including when minimized to the tray); on exit the fans go back under the board's control. With a curve the program reads the sensor every 4 seconds: it speeds up quickly (up to +20 % per step) and slows down smoothly (−4 % per step); cooling by less than 3 °C does not lower the speed. If the sensor can no longer be read — 100 %. The settings are saved.",
            // Hardware.cs — sensors, fans
            "Windows не отдаёт температуру процессора без драйвера", "Windows does not expose the CPU temperature without a driver",
            "Температура процессора доступна только с правами администратора (и не на всех ПК)", "The CPU temperature is available only with administrator rights (and not on every PC)",
            "Температура ACPI-зоны: близка к процессорной, но это не датчик ядра", "ACPI thermal zone temperature: close to the CPU's, but not a core sensor",
            "Датчик гибридного процессора AMD (общий кристалл с графикой)", "AMD APU sensor (the die is shared with the graphics)",
            "Нет датчика: температуру модулей памяти можно прочитать только через шину SMBus, а для этого нужен драйвер", "No sensor: memory module temperature can only be read over the SMBus, which needs a driver",
            "Датчик SMBIOS (Win32_TemperatureProbe)", "SMBIOS sensor (Win32_TemperatureProbe)",
            "Вентилятор видеокарты", "Graphics card fan",
            "Вентилятор видеокарты {0}", "Graphics card fan {0}",
            "Системный вентилятор", "System fan",
            "Вентилятор (WMI)", "Fan (WMI)",
            "Есть, скорость не сообщает", "Present, does not report its speed",
            "Ошибка устройства (код {0})", "Device error (code {0})",
            "Нужен запуск от имени администратора", "Run as administrator to control it",
            "Только чтение: управление вентиляторами AMD не поддерживается", "Read-only: AMD fan control is not supported",
            "Управление вентиляторами доступно только для видеокарт NVIDIA", "Fan control is available only for NVIDIA graphics cards",
            "Видеокарта не найдена", "Graphics card not found",
            "Датчики уже закрыты", "Sensors are already closed",
            "Библиотека NVIDIA (nvml.dll) недоступна", "The NVIDIA library (nvml.dll) is not available",
            "Библиотека NVIDIA не инициализирована", "The NVIDIA library is not initialized",
            "Неверный номер видеокарты или вентилятора", "Invalid graphics card or fan number",
            "Драйвер NVIDIA не поддерживает ручное управление этим вентилятором", "The NVIDIA driver does not support manual control of this fan",
            "Драйвер NVIDIA отказал в доступе (нет прав)", "The NVIDIA driver denied access (no permission)",
            "Эта версия драйвера NVIDIA не умеет управлять вентиляторами", "This NVIDIA driver version cannot control fans",
            "Видеокарта NVIDIA перестала отвечать", "The NVIDIA graphics card stopped responding",
            "Ошибка NVML {0}", "NVML error {0}",
            "вент. {0} %", "fan {0} %",
            "вент. {0} об/мин", "fan {0} RPM",
        };
    }
}
