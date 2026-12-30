# certui WPF (.NET Framework 4.7.2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Перенести certui (проверка SSL/TLS-сертификатов на веб- и почтовых портах) с Python/PySide6 на C# + WPF под .NET Framework 4.7.2: один лёгкий `CertUi.exe` без зависимостей, мгновенный старт, полная цепочка сертификатов, тот же табличный UI.

**Architecture:** Один WPF-проект `src/CertUi` (WinExe, net472): ядро без WPF в `Core/` (модели, HostParser, Classification, DetailsFormatter, ConfigStore, Probe на TcpClient/SslStream/X509Chain), UI в `MainWindow.xaml/.cs`, `DetailWindow.xaml/.cs`, `ResultRow.cs`. Тесты — xUnit-проект `tests/CertUi.Tests` (net472) со ссылкой на exe-проект.

**Tech Stack:** C# 7.3, WPF, .NET Framework 4.7.2, локально установленный .NET SDK 10 (`.dotnet/`), `Microsoft.NETFramework.ReferenceAssemblies.net472`, xUnit, JavaScriptSerializer (System.Web.Extensions), без рантайм-NuGet.

**Spec:** `docs/superpowers/specs/2026-12-30-certui-wpf-design.md`

## Global Constraints

- Цель приложения: `net472`, `UseWPF=true`, `OutputType=WinExe`, `LangVersion=7.3`; рантайм-зависимостей NuGet нет; в выходной папке обязателен только `CertUi.exe`.
- Весь UI и сообщения об ошибках — на русском.
- Таймаут одной проверки — 5 с; параллельных проверок — до 8 (`SemaphoreSlim(8)`); порог «истекает скоро» — 30 дней.
- Режимы: `Tls`, `Smtp`, `Imap`, `Pop3`; предустановки в порядке: 443 TLS, 465 TLS, 993 TLS, 995 TLS, 587 SMTP, 25 SMTP, 143 IMAP, 110 POP3.
- Маркеры перехвата — только по Issuer листа/цепочки: kaspersky/касперск→Kaspersky, eset→ESET, avast→Avast, avg→AVG, bitdefender→Bitdefender, dr.web/drweb→Dr.Web, доктор веб→Доктор Веб, adguard→AdGuard.
- `config.json` рядом с exe (`DefaultConfigPath`), фолбэк `%APPDATA%\certui\config.json`; ключи snake_case (`version`, `hosts`, `selected_ports`, `custom_port`, `custom_mode`, `window_width`, `window_height`, `window_left`, `window_top`, `window_maximized`), чтение без учёта регистра, `window_geometry` игнорируется.
- Тесты не используют внешнюю сеть; сертификаты и локальные серверы — только в `tests/CertUi.Tests`.
- Python-версия в ветке `feat/certui` не изменяется; работа идёт в ветке `feat/wpf` от `main`.
- Коммит после каждой задачи; сообщения коммитов на английском.

## Review Focus

- Хост-мусор: `https://mail.example.com:993/imap`, регистр, точка в конце, IDN, повторы, IPv4/IPv6, `foo::bar` — нормализуется или отбрасывается без падения.
- Враждебные/молчащие серверы: отказ STARTTLS, таймаут, мусор/не-UTF-8, обрыв — быстрая ошибка в строке, остальные строки не страдают; побайтовое чтение строк не съедает байты TLS.
- Сертификаты: без CN (только SAN), кириллица в subject/issuer, просроченный, самоподписанный с чужим именем (NameMismatch важнее Untrusted), недоверенный — сертификат всё равно показывается.
- `config.json`: отсутствует/битый/Python-формат/регистр ключей/недоступный каталог — значения по умолчанию и фолбэк, без падения.
- UI: результаты приходят в произвольном порядке и попадают в свои строки; сортировка не ломает открытие деталей; закрытие окна во время проверки не роняет приложение.

---

### Task 1: .NET SDK, каркас решения и проверка сборки WPF net472

**Files:**
- Modify: `.gitignore`
- Create: `CertUi.sln`, `src/CertUi/CertUi.csproj`, `src/CertUi/App.xaml`, `src/CertUi/App.xaml.cs`, `src/CertUi/MainWindow.xaml`, `src/CertUi/MainWindow.xaml.cs`, `tests/CertUi.Tests/CertUi.Tests.csproj`

**Interfaces:**
- Consumes: ничего
- Produces: собираемый `src/CertUi/bin/Release/net472/CertUi.exe`; тестовый проект `tests/CertUi.Tests` (xUnit, net472), ссылающийся на `CertUi.csproj`.

- [ ] **Step 1: Ветка и локальный .NET SDK**

```powershell
cd F:\opencode\project\certui
git switch main
git switch -c feat/wpf
Invoke-WebRequest -Uri https://dot.net/v1/dotnet-install.ps1 -OutFile .dotnet-install.ps1
.\.dotnet-install.ps1 -Channel 10.0 -InstallDir .dotnet
Remove-Item .dotnet-install.ps1
.\.dotnet\dotnet.exe --version
```

Добавить в `.gitignore`: `.dotnet/`, `bin/`, `obj/`, `TestResults/`, `*.user`.
(Файлы `docs/superpowers/specs/2026-12-30-certui-wpf-design.md` и `docs/superpowers/plans/2026-12-30-certui-wpf.md` закоммитить в `main` до создания ветки.)

- [ ] **Step 2: Создать csproj и минимальное WPF-приложение**

`src/CertUi/CertUi.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net472</TargetFramework>
    <UseWPF>true</UseWPF>
    <RootNamespace>CertUi</RootNamespace>
    <AssemblyName>CertUi</AssemblyName>
    <LangVersion>7.3</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net472" Version="1.0.3" PrivateAssets="all" />
    <Reference Include="System.Web.Extensions" />
  </ItemGroup>
</Project>
```

`App.xaml` (`StartupUri="MainWindow.xaml"`), `App.xaml.cs` (`public partial class App : Application {}`), `MainWindow.xaml` (окно 400×200 с `TextBlock Text="certui"`), `MainWindow.xaml.cs` (`InitializeComponent()`).

`tests/CertUi.Tests/CertUi.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <LangVersion>7.3</LangVersion>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net472" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\CertUi\CertUi.csproj" />
  </ItemGroup>
</Project>
```

`CertUi.sln`: `.\.dotnet\dotnet.exe new sln -n CertUi`, затем `dotnet sln add src\CertUi\CertUi.csproj tests\CertUi.Tests\CertUi.Tests.csproj`.

- [ ] **Step 3: Собрать и проверить запуск**

Run: `.\.dotnet\dotnet.exe build src\CertUi\CertUi.csproj -c Release`
Expected: `Build succeeded`, существует `src\CertUi\bin\Release\net472\CertUi.exe`.

Run: запустить exe (`Start-Process`), через 2 с проверить, что процесс жив, затем `CloseMainWindow()` и дождаться выхода.
Expected: процесс запущен и корректно закрылся. Если сборка WPF под net472 не заводится — остановиться и зафиксировать проблему (не переключать target самовольно).

- [ ] **Step 4: Commit**

```powershell
git add .gitignore CertUi.sln src tests
git commit -m "scaffold net472 WPF project and test project"
```

---

### Task 2: Ядро — модели, HostParser, Classification, DetailsFormatter

**Files:**
- Create: `src/CertUi/Core/Models.cs`, `src/CertUi/Core/HostParser.cs`, `src/CertUi/Core/Classification.cs`, `src/CertUi/Core/DetailsFormatter.cs`
- Test: `tests/CertUi.Tests/HostParserTests.cs`, `tests/CertUi.Tests/ClassificationTests.cs`, `tests/CertUi.Tests/DetailsFormatterTests.cs`

**Interfaces (namespace `CertUi.Core`, public):**
- `enum PortMode { Tls, Smtp, Imap, Pop3 }`, `enum CertStatus { Intercepted, Expired, NameMismatch, Untrusted, Soon, Ok, Error }`
- `class PortSpec : IEquatable<PortSpec>`: `int Port`, `PortMode Mode`, конструктор `(int port, PortMode mode)`, `Equals`/`GetHashCode`.
- `class CertInfo`: `string Subject, Issuer, Serial, Sha256; DateTimeOffset NotBefore, NotAfter; List<string> San; string Cn` (Cn может быть null).
- `class ChainItem`: `string Subject, Issuer; DateTimeOffset NotBefore, NotAfter`.
- `class ProbeResult`: `string Host; int Port; PortMode Mode; CertStatus Status; string Error; CertInfo Cert; List<ChainItem> Chain; int? DaysLeft; bool Trusted; string VerifyError; bool Intercepted; string InterceptedBy; string TlsVersion; string Cipher; DateTimeOffset CheckedAt`.
- `static class PortModes`: `string ToKey(PortMode)`, `bool TryParse(string, out PortMode)` (case-insensitive, `tls/smtp/imap/pop3`), `string Label(PortMode)` (`TLS`, `SMTP STARTTLS`, `IMAP STARTTLS`, `POP3 STARTTLS`).
- `static class Presets`: `PortSpec[] Ports` (порядок из Global Constraints), `Dictionary<string,string> InterceptMarkers`.
- `static class HostParser`: `string NormalizeHost(string raw)`, `List<string> ParseHosts(string text)`, `List<PortSpec> CollectPorts(IEnumerable<int> selected, bool customEnabled, int? customPort, PortMode customMode)`.
- `static class Classification`: `const int SoonDays = 30`, `int DaysLeft(DateTimeOffset notAfter, DateTimeOffset now)`, `string DetectInterception(string issuer, IEnumerable<ChainItem> chain)`, `CertStatus ClassifyStatus(DateTimeOffset notAfter, DateTimeOffset now, string verifyError, string interceptedBy)`, `string StatusText(ProbeResult result)`.
- `static class DetailsFormatter`: `string FormatDetails(ProbeResult result)`.

**Поведение:** точный перенос Python-версии (`certui/core.py`, `detail_dialog.py`): правила `NormalizeHost` (схема/путь/порт, `[ipv6]`, завершающая точка, IDN через `IdnMapping`, запрет пробелов/`/`/`\`/`@`; строка с >1 `:` без скобок валидна только как IPv6, иначе `null`), `ParseHosts` (разделители `[,\s]+`, порядок, уникальность), `CollectPorts` (предустановки в порядке `Presets.Ports`, свой порт переопределяет режим с тем же портом), `DaysLeft` (floor от `(notAfter-now).TotalDays`), `DetectInterception` (только issuer листа и issuer элементов цепочки, case-insensitive подстрока, первый маркер), `ClassifyStatus` (Intercepted → Expired → NameMismatch при verifyError, содержащем `hostname mismatch`/`ip address mismatch`/`not valid for` → Untrusted при непустом verifyError → Soon при days<30 → Ok), `StatusText` («Перехват (Kaspersky)», «Перехват (Kaspersky, нет доверия)», «Просрочен», «Имя не совпадает», «Нет доверия», «Истекает скоро», «ОК», «Ошибка»), `FormatDetails` (русский многострочный текст: `Домен: host:port`, `Режим:`, `Статус:`, `Ошибка:`, `Ошибка проверки доверия:`, `Обнаружен перехват TLS:`, `TLS: версия, шифр`, блок `Сертификат:` с Subject/Issuer/CN/сроками в локальном времени `dd.MM.yyyy HH:mm:ss`/днями/серийником/SHA-256/SAN, блок `Цепочка:` с `N. subject → issuer (from — to)`, либо `Сертификат не получен`).

- [ ] **Step 1: Написать падающие тесты**

`HostParserTests`:
```csharp
Assert.Equal("example.com", HostParser.NormalizeHost(" Example.COM "));
Assert.Equal("mail.example.com", HostParser.NormalizeHost("https://mail.example.com:993/imap"));
Assert.Equal("mail.example.com", HostParser.NormalizeHost("mail.example.com."));
Assert.Equal("xn--e1afmkfd.xn--p1ai", HostParser.NormalizeHost("пример.рф"));
Assert.Equal("1.2.3.4", HostParser.NormalizeHost("1.2.3.4:443"));
Assert.Equal("::1", HostParser.NormalizeHost("[::1]:443"));
Assert.Equal("::1", HostParser.NormalizeHost("::1"));
Assert.Null(HostParser.NormalizeHost("mail.example.com/imap"));
Assert.Null(HostParser.NormalizeHost("https://"));
Assert.Null(HostParser.NormalizeHost("  "));
Assert.Null(HostParser.NormalizeHost("foo::bar"));
Assert.Null(HostParser.NormalizeHost("a:::b"));
Assert.Equal(new[]{"example.com","mail.example.com","a.example"},
    HostParser.ParseHosts("Example.com, mail.example.com\nEXAMPLE.COM  a.example"));
Assert.Equal(new[]{ new PortSpec(443, PortMode.Tls), new PortSpec(993, PortMode.Tls), new PortSpec(587, PortMode.Tls) },
    HostParser.CollectPorts(new[]{443,993,587}, true, 587, PortMode.Tls));
Assert.Empty(HostParser.CollectPorts(new int[0], true, 70000, PortMode.Imap));
Assert.Equal(new[]{ new PortSpec(8443, PortMode.Imap) },
    HostParser.CollectPorts(new int[0], true, 8443, PortMode.Imap));
```

`ClassificationTests`:
```csharp
var now = new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
Assert.Equal(1, Classification.DaysLeft(now.AddDays(1).AddHours(23), now));
Assert.Equal(-1, Classification.DaysLeft(now.AddHours(-1), now));
Assert.Equal("Kaspersky", Classification.DetectInterception("CN=Kaspersky Anti-Virus Personal Root Certificate, O=AO Kaspersky Lab", new ChainItem[0]));
Assert.Equal("Kaspersky", Classification.DetectInterception("CN=Лаборатория Касперского", new ChainItem[0]));
Assert.Null(Classification.DetectInterception("CN=Let's Encrypt R3", new[]{ new ChainItem{ Subject="CN=kaspersky.com", Issuer="CN=Let's Encrypt R3", NotBefore=now, NotAfter=now }}));
Assert.Null(Classification.DetectInterception("", new ChainItem[0]));
Assert.Equal(CertStatus.Intercepted, Classification.ClassifyStatus(now.AddDays(-1), now, "expired", "Kaspersky"));
Assert.Equal(CertStatus.Expired, Classification.ClassifyStatus(now.AddDays(-1), now, null, null));
Assert.Equal(CertStatus.NameMismatch, Classification.ClassifyStatus(now.AddDays(100), now, "Hostname mismatch, certificate is not valid for 'x'", null));
Assert.Equal(CertStatus.Untrusted, Classification.ClassifyStatus(now.AddDays(100), now, "self-signed certificate", null));
Assert.Equal(CertStatus.Soon, Classification.ClassifyStatus(now.AddDays(10), now, null, null));
Assert.Equal(CertStatus.Ok, Classification.ClassifyStatus(now.AddDays(30), now, null, null));
```
`StatusText`: Intercepted+Trusted→«Перехват (Kaspersky)», Intercepted+!Trusted→«Перехват (Kaspersky, нет доверия)», Ok→«ОК», Soon→«Истекает скоро», Expired→«Просрочен», NameMismatch→«Имя не совпадает», Untrusted→«Нет доверия», Error→«Ошибка».

`DetailsFormatterTests`: для `ProbeResult` со статусом `Ok`, сертификатом (`CN=example.com`, `Issuer=CN=Test CA`, `Sha256=new string('A',64)`, `San=["example.com"]`, даты/дни) и цепочкой из 1 элемента: содержит `example.com:443`, `TLS`, `SHA-256`, `Цепочка`, не содержит `Перехват`; для `Error` без сертификата: содержит `Сертификат не получен` и текст ошибки; для `Intercepted`/`InterceptedBy="Kaspersky"`: содержит `Обнаружен перехват TLS: Kaspersky`.

- [ ] **Step 2: Запустить тесты — убедиться, что падают**

Run: `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`
Expected: ошибки компиляции — типы `CertUi.Core.*` не найдены.

- [ ] **Step 3: Реализовать `Models.cs`, `HostParser.cs`, `Classification.cs`, `DetailsFormatter.cs`** по Interfaces/поведению.

- [ ] **Step 4: Запустить тесты — зелёные**

Run: `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`
Expected: все passed.

- [ ] **Step 5: Commit**

```powershell
git add src/CertUi/Core tests/CertUi.Tests
git commit -m "add core models, host parsing, classification and details formatter"
```

---

### Task 3: ConfigStore

**Files:**
- Create: `src/CertUi/Core/Config.cs`
- Test: `tests/CertUi.Tests/ConfigTests.cs`

**Interfaces:**
- `class AppConfig`: `int Version=1; string Hosts=""; List<int> SelectedPorts=[443,465,993,995]; int? CustomPort=null; PortMode CustomMode=PortMode.Tls; double? WindowWidth, WindowHeight, WindowLeft, WindowTop; bool WindowMaximized;`
- `static class ConfigStore`:
  - `AppConfig Defaults()`
  - `AppConfig Normalize(IDictionary<string, object> raw)` — ключи без учёта регистра; невалидные значения → значения по умолчанию (порты 1..65535 int, `selected_ports` — массив валидных int без дублей, `custom_port` — int 1..65535 или null, `custom_mode` — строка из `PortModes.TryParse` иначе `Tls`, `window_*` — конечные double, `window_maximized` — bool, `hosts` — string, `version` всегда 1).
  - `AppConfig Load(string path = null)` — null → `DefaultConfigPath()`; отсутствие/любая ошибка разбора/не словарь → `Defaults()`.
  - `void Save(AppConfig config, string path = null)` — нормализация, создать каталог, временный файл в том же каталоге, `File.Replace` если файл существует иначе `File.Move`; исключения пробрасываются.
  - `string DefaultConfigPath(string baseDir = null)` — `baseDir ?? AppDomain.CurrentDomain.BaseDirectory`; если в каталог можно записать пробный файл (создать и удалить) → `Path.Combine(base, "config.json")`, иначе `%APPDATA%\certui\config.json` (если APPDATA пуст — `Environment.GetFolderPath(SpecialFolder.ApplicationData)`).
- Сериализация `JavaScriptSerializer`; сохранение пишет словарь с ключами `version`, `hosts`, `selected_ports`, `custom_port`, `custom_mode`, `window_width`, `window_height`, `window_left`, `window_top`, `window_maximized`.

**Тесты `ConfigTests`:**
- missing file → defaults; corrupt json → defaults.
- Python-совместимость: файл `{"version":1,"hosts":"example.com","selected_ports":[443,993],"custom_port":8443,"custom_mode":"smtp","window_geometry":"base64=="}` → hosts/ports/customPort=8443/customMode=Smtp, без исключения.
- PascalCase-ключи (`{"Hosts":"a.example","Selected_Ports":[465]}`) читаются.
- `custom_port: null` → `CustomPort == null`; невалидные значения (`selected_ports: [443,"x",70000,-1]`, `custom_mode:"ftp"`, `window_width:"bad"`) → нормализация как в Python-тесте.
- `Save`+`Load` roundtrip (hosts, ports, custom_port/mode, window_width/height/left/top/maximized); в тексте файла есть `"selected_ports"`, временных файлов не осталось.
- `DefaultConfigPath(writableTmpDir) == Path.Combine(dir, "config.json")`; для `baseDir` = путь к обычному файлу (каталог недоступен) и подменённом `APPDATA` → `%APPDATA%\certui\config.json`.

- [ ] **Step 1: Написать `ConfigTests` (падающие).**
- [ ] **Step 2: Запустить — RED (`ConfigStore` не найден).**
- [ ] **Step 3: Реализовать `Config.cs`.** Рекомендация: `JavaScriptSerializer.DeserializeObject` возвращает `Dictionary<string, object>`/`object[]`; для сохранения собирать `Dictionary<string, object>` вручную.
- [ ] **Step 4: Запустить — GREEN.**
- [ ] **Step 5: Commit** `git add src/CertUi/Core/Config.cs tests/CertUi.Tests/ConfigTests.cs; git commit -m "add portable config store compatible with python config"`

---

### Task 4: Probe — TLS, STARTTLS, цепочка, перехват

**Files:**
- Create: `src/CertUi/Core/Probe.cs`
- Test: `tests/CertUi.Tests/TestCerts.cs`, `tests/CertUi.Tests/TestServers.cs`, `tests/CertUi.Tests/ProbeTests.cs`

**Interfaces:**
- `static class Probe`: `ProbeResult Run(string host, int port, PortMode mode, TimeSpan? timeout = null, DateTimeOffset? now = null, X509Certificate2Collection customTrustRoots = null)` — синхронный, таймаут по умолчанию 5 с, `now` по умолчанию `DateTimeOffset.UtcNow`, **никогда не бросает исключений** (любая ошибка → `CertStatus.Error`, русский `Error`).

**Поведение (по дизайну §5.2):**
- TCP `TcpClient`, подключение с таймаутом (`ConnectAsync` + `Task.Wait(ms)`), `ReceiveTimeout`/`SendTimeout`, `NetworkStream.ReadTimeout/WriteTimeout = timeout`.
- STARTTLS-диалоги: SMTP (220 → `EHLO certui` → многострочный 250 → `STARTTLS` → 220; голый `250` без текста допустим), IMAP (`* OK` → `a001 STARTTLS` → `a001 OK`), POP3 (`+OK` → `STLS` → `+OK`). Побайтовое чтение строк до `\n` (лимит 4096, без буферизации), UTF-8 с заменой, управляющие символы из ответа удаляются. Ошибки: `Сервер отклонил STARTTLS (<ответ>)`, `Таймаут ожидания ответа сервера`, `Соединение закрыто сервером`, `Сервер не принял подключение: <ответ>`, `Сервер не ответил на STARTTLS`, `Не удалось подключиться: <текст>`, `Ошибка TLS: <текст>`, `Таймаут TLS-рукопожатия`.
- TLS: `SslStream(networkStream, false, callback)`, `AuthenticateAsClient(host, null, SslProtocols.None, false)`; callback запоминает лист (`X509Certificate2`), `X509Chain` и `SslPolicyErrors`, возвращает `true`.
  - Обычный режим (`customTrustRoots == null`): `Trusted = errors == SslPolicyErrors.None`; `VerifyError` при недоверии: если есть `RemoteCertificateNameMismatch` → `Hostname mismatch, certificate is not valid for '<host>'` (для IP-литерала `IP address mismatch, certificate is not valid for '<host>'`), иначе `Ошибка цепочки: <статусы/ChainStatus>`. Имя имеет приоритет над ошибкой цепочки.
  - Режим `customTrustRoots`: своя проверка `X509Chain` (`TrustMode=CustomRootTrust`, `CustomTrustStore=customTrustRoots`, `RevocationMode=NoCheck`, `UrlRetrievalTimeout=2s`, промежуточные из Schannel-цепочки в `ExtraStore`), имя — по флагу `RemoteCertificateNameMismatch`; `VerifyError` строится по тем же правилам; для отображения — `ChainElements` своей цепочки.
  - Цепочка обычного режима — `ChainElements` переданного Schannel `X509Chain` (если пусто/`null` → `[лист]`).
  - TLS-версия: `SslProtocol` → `TLS 1.2`/`TLS 1.3` (по числовому значению, неизвестное → `ToString()`); шифр: `CipherAlgorithm` + `CipherStrength`.
  - Извлечение `CertInfo`: Subject/Issuer — `X509Certificate2.Subject`/`Issuer`; CN — часть `CN=` из Subject (или null); SAN — `X509SubjectAlternativeNameExtension` (DNS + IP); Serial — big-endian hex верхним регистром из `GetSerialNumber()` (reversed bytes, без ведущих нулей: для serial 1234 → `4D2`); SHA-256 — `GetCertHashString(HashAlgorithmName.SHA256)`; даты — UTC `DateTimeOffset`.
  - Разбор сертификата/цепочки в try/catch → `Ошибка разбора сертификата: <текст>`.
- После данных: `DaysLeft`, `DetectedBy = Classification.DetectInterception(cert.Issuer, chain)`, `Status = Classification.ClassifyStatus(...)`, `CheckedAt = current`, `Trusted`, `VerifyError`, `TlsVersion`, `Cipher`; сокет/поток закрываются в `finally`.

**Тестовые помощники:**
- `TestCerts.cs`: `MakeCa(string cn, string org = null)` → `X509Certificate2` с закрытым ключом (RSA 2048, self-signed через `CertificateRequest`, BasicConstraints CA=true, KeyUsage CertSign; validity now−1d..now+10y); `MakeLeaf(X509Certificate2 ca, string cn, IEnumerable<string> sanDns = null, IEnumerable<string> sanIps = null, DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null)` (CN=null допустим; SAN через `SubjectAlternativeNameBuilder`; подпись `Create(ca, ...)`; экспорт/импорт PFX чтобы был private key для сервера); `clientRoots = new X509Certificate2Collection(ca)`.
- `TestServers.cs`: `IDisposable`-классы/фабрики `TestTlsServer.Start(cert)`, `TestStartTlsServer.Start(PortMode mode, cert, bool refuse = false)`, `TestRawServer.Start(Action<NetworkStream> handler)`, свойство `int Port`. Слушатель dual-mode IPv6+IPv4 (`TcpListener(IPAddress.IPv6Any, 0)` + `DualMode=true`), цикл accept в фоновом потоке, каждое соединение обслуживается своим потоком (минимум 2 соединения подряд), серверная сторона `SslStream.AuthenticateAsServer(cert, false, SslProtocols.Tls12, false)`. STARTTLS-сервер отдаёт приветствия/ответы из дизайна и при `refuse` — `502`/`a001 NO`/`-ERR`; `TestRawServer` с молчащим/мусорным хендлером. `Dispose` останавливает слушатель.

**Тесты `ProbeTests`** (локальный loopback, `now = DateTimeOffset.UtcNow`, валидность leaf по реальному времени +31 день, host `"localhost"`):
1. `TrustedTlsOk`: доверенный `clientRoots` → `Ok`, `Trusted=true`, `VerifyError=null`, `Cert.Cn=="localhost"`, `TlsVersion` начинается с `TLS`, `DaysLeft` по переданному `now` (`notAfter=now+31d-1h` → 30), `Chain` содержит лист.
2. `UntrustedShowsCert`: без roots → `Untrusted`, `Trusted=false`, `VerifyError` непуст, `Cert` заполнен.
3. `StartTlsModesOk` (`[Theory]` smtp/imap/pop3): доверенные roots → `Ok`, `Mode` сохранён.
4. `StartTlsRefusedIsError`: smtp refuse → `Error`, `Error` содержит `отклонил STARTTLS`, `Cert==null`.
5. `TimeoutIsError`: `TestRawServer` спит 1 с, `timeout=200ms`, mode smtp → `Error`, `Error` содержит `Таймаут`.
6. `GarbageServerIsError`: raw шлёт `0xFF 0xFE " not tls\r\n"` и закрывает, mode tls → `Error`, без исключения.
7. `InterceptedKasperskyTrusted`: CA CN `Kaspersky Anti-Virus Personal Root Certificate`, org `AO Kaspersky Lab`, roots=CA → `Intercepted`, `InterceptedBy=="Kaspersky"`, `Trusted=true`, `StatusText=="Перехват (Kaspersky)"`.
8. `InterceptedKasperskyUntrusted`: то же без roots → `Intercepted`, `Trusted=false`, `StatusText=="Перехват (Kaspersky, нет доверия)"`.
9. `ExpiredCert`: leaf notBefore=now−10d, notAfter=now−1d, roots=CA → `Expired`, `DaysLeft < 0`, `Cert` заполнен.
10. `NameMismatch`: CA доверенный, leaf `other.example` → `NameMismatch`.
11. `IpHostWithoutCn`: leaf cn=null, sanIps=`127.0.0.1`, roots=CA, host `127.0.0.1` → `Ok`, `Cert.Cn==null`, `Cert.San` содержит `127.0.0.1`.
12. `ChainIncludesRoot`: CA→leaf, roots=CA → `Trusted=true`, `Chain.Count == 2` (лист и корень).
13. `SelfSignedWrongNameIsNameMismatch`: leaf `other.example` без roots (ошибка цепочки + имени) → `NameMismatch`, `Error==null`.

- [ ] **Step 1: Написать `TestCerts.cs`, `TestServers.cs`, `ProbeTests.cs`.**
- [ ] **Step 2: Запустить — RED (`Probe` не найден / тесты падают).**
- [ ] **Step 3: Реализовать `Probe.cs`.**
- [ ] **Step 4: Запустить все тесты — GREEN; при необходимости добавить `[Collection]`/таймауты, чтобы тесты не висели.**
- [ ] **Step 5: Commit** `git add src/CertUi/Core/Probe.cs tests/CertUi.Tests; git commit -m "add TLS and STARTTLS probe with full chain and interception detection"`

---

### Task 5: UI-хелперы и главное окно WPF

**Files:**
- Create: `src/CertUi/Core/UiFormatting.cs`, `src/CertUi/ResultRow.cs`
- Modify: `src/CertUi/MainWindow.xaml`, `src/CertUi/MainWindow.xaml.cs`
- Test: `tests/CertUi.Tests/UiFormattingTests.cs`

**Interfaces:**
- `static class StatusPalette` (Core): `string BackgroundHex(CertStatus status)` → `Ok "#D9F2D9"`, `Soon "#FFF4C2"`, `Intercepted "#FFE0B2"`, остальные `"#F8D7DA"`.
- `static class Summary` (Core): `string Build(int done, int total, IEnumerable<ProbeResult> results, DateTimeOffset? finishedAt = null)` → `Проверено {done} из {total} · ОК {ok} · Истекает {soon} · Ошибок {err} · Перехват {intc}` (+ ` · HH:mm:ss` локального времени при `finishedAt != null`); `err` = Expired+NameMismatch+Untrusted+Error.
- `class ResultRow : INotifyPropertyChanged` (WPF-проект): `string Host; int Port; PortMode Mode; ProbeResult Result;` + свойства для биндинга `HostText, PortText, ModeText, StatusText, DaysText, ValidUntilText, IssuerText, CnText, RowBackground (Brush)`; метод `Apply(ProbeResult result)` обновляет все свойства и `PropertyChanged`; при `Error` `StatusText = "Ошибка: " + result.Error`; `RowBackground` из `StatusPalette.BackgroundHex`; tooltip-текст `TooltipText` = `Error ?? VerifyError ?? ""`.

**Тесты `UiFormattingTests`:**
- `BackgroundHex(Ok)=="#D9F2D9"`, Soon, Intercepted, Error/Expired/Untrusted/NameMismatch → `#F8D7DA`.
- `Summary.Build(2, 2, [Ok, Error], null) == "Проверено 2 из 2 · ОК 1 · Истекает 0 · Ошибок 1 · Перехват 0"`; с `finishedAt` оканчивается на ` · ЧЧ:ММ:СС`; для Intercepted/Soon/Expired счётчики верные.

**MainWindow.xaml / .cs (табличный UI как в Python-версии):**
- Окно 1100×600, заголовок `certui — проверка SSL-сертификатов`; сетка строк:
  1. `Label "Домены:"` + `TextBox x:Name="HostsBox"` (подсказка `example.com, mail.example.com`; Enter запускает проверку).
  2. `Порты:` + `CheckBox`-ы для `Presets.Ports` (подписи портов, ToolTip — `PortModes.Label`), `x:Name` или словарь `Dictionary<int, CheckBox> _portChecks`.
  3. `CheckBox "Свой порт:"` (`CustomEnabledBox`), `TextBox` для номера (`CustomPortBox`, только цифры, 1..65535, по умолчанию 8443), `ComboBox` режимов (`CustomModeBox`, Items — `PortMode` значения, отображается `PortModes.Label`), растяжка, `Button "Проверить"` (`CheckButton`, IsDefault=False; Enter в HostsBox).
  4. `DataGrid x:Name="ResultsGrid"`: `AutoGenerateColumns=False`, `IsReadOnly=True`, `SelectionMode=Single`, `SelectionUnit=FullRow`, `CanUserSortColumns` (выключено во время проверки, включено после), колонки `Домен`(HostText), `Порт`(PortText, SortMemberPath=Port), `Режим`(ModeText), `Статус`(StatusText), `Дней`(DaysText), `Действителен до`(ValidUntilText), `Издатель`(IssuerText), `CN`(CnText); `ItemsSource = _rows` (`ObservableCollection<ResultRow>`); `RowStyle` — `Background="{Binding RowBackground}"`, `Foreground="Black"`, `ToolTip="{Binding TooltipText}"`; колонка Издатель `Width="*"`, CN `Width="Auto"`.
  5. `TextBlock x:Name="StatusText"` — сводка `Summary.Build`.
- Загрузка конфига в конструкторе/`Loaded`: hosts, отмеченные порты, custom_enabled = `CustomPort != null`, custom_port (значение или 8443), custom_mode; геометрия: если `WindowWidth/Height > 0` — задать, `Left/Top` — если заданы; `WindowMaximized` → `WindowState=Maximized` (при отсутствии — центр экрана/`CenterScreen`).
- `CheckButton_Click` (`async void` с try/catch): `ParseHosts(HostsBox.Text)`, `CollectPorts(...)`; пусто → `MessageBox.Show(this, ...)`; иначе `_rows.Clear()`, `_completed.Clear()`, создать `ResultRow` на каждую пару host×spec со статусом «Проверка…», заблокировать поля/кнопку и сортировку; `var sem = new SemaphoreSlim(8);` для каждой строки: `await sem.WaitAsync()` → `var res = await Task.Run(() => Probe.Run(row.Host, row.Port, row.Mode, TimeSpan.FromSeconds(5)))` → если окно закрыто (`_closed`) выйти → `row.Apply(res)`, `_completed.Add(res)`, обновить `StatusText = Summary.Build(_completed.Count, _rows.Count, _completed)`; в `finally sem.Release()`; `await Task.WhenAll(tasks)`; если `_closed` выйти; `FinishCheck()`: разблокировать поля/кнопку/сортировку, установить сортировку по умолчанию (`ICollectionView` SortDescriptions Host Asc, Port Asc), `StatusText = Summary.Build(..., DateTimeOffset.Now)`, сохранить конфиг (ошибки `Save` проглотить).
- `Closing`: `_closed = true`, сохранить конфиг (для maximized писать `RestoreBounds` + `WindowMaximized=true`, иначе текущие Left/Top/Width/Height), ошибки проглотить.
- Закрытие окна во время проверки: никаких обращений к UI после `_closed`; `async`-продолжения после закрытия просто выходят.

- [ ] **Step 1: Написать `UiFormattingTests` (падающие).**
- [ ] **Step 2: RED.**
- [ ] **Step 3: Реализовать `UiFormatting.cs`, `ResultRow.cs`, `MainWindow.xaml/.cs`.**
- [ ] **Step 4: GREEN: `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`.**
- [ ] **Step 5: Ручная проверка окна**: собрать Release, запустить exe, убедиться, что окно открылось (процесс жив), закрыть `CloseMainWindow()`, проверить, что рядом с exe появился `config.json` с `hosts`, `selected_ports`, `window_width` и т.п.
- [ ] **Step 6: Commit** `git add src/CertUi tests/CertUi.Tests; git commit -m "add WPF main window with results table and parallel probing"`

---

### Task 6: Окно деталей, README, финальная сборка и проверка

**Files:**
- Create: `src/CertUi/DetailWindow.xaml`, `src/CertUi/DetailWindow.xaml.cs`, `README.md`
- Modify: `src/CertUi/MainWindow.xaml.cs` (двойной клик/Enter → детали)

**Interfaces:**
- `class DetailWindow : Window`: конструктор `DetailWindow(ProbeResult result)`; заголовок `Сертификат: {Host}:{Port}`; `TextBox` только для чтения, многострочный, `AcceptsReturn=True`, `VerticalScrollBarVisibility=Auto`, моноширинный `Consolas`, текст `DetailsFormatter.FormatDetails(result)`; кнопки «Копировать сведения» (`Clipboard.SetText` текста) и «Закрыть» (`IsCancel=True`); размер 760×560, `WindowStartupLocation=CenterOwner`.
- В `MainWindow`: `ResultsGrid.MouseDoubleClick` — если источник внутри `DataGridRow` и `SelectedItem is ResultRow row && row.Result != null` → `new DetailWindow(row.Result) { Owner = this }.ShowDialog()`; `ResultsGrid.PreviewKeyDown` — Enter на выбранной строке с `Result != null` открывает то же окно; обработка ошибок открытия не роняет окно.

**README.md (русский, коротко):** что это; требования — Windows с .NET Framework 4.7.2+ (встроен в Windows 10/11); запуск `CertUi.exe` (портативный, без установки); функции (порты/режимы, таблица, статусы/цвета, перехват антивирусом, окно деталей с полной цепочкой, конфиг рядом с exe); сборка: `.\.dotnet\dotnet.exe build src\CertUi\CertUi.csproj -c Release` (нужен локальный SDK в `.dotnet/`, ставится `dotnet-install.ps1 -Channel 10.0 -InstallDir .dotnet`); тесты: `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`; примечание, что папка `.dotnet/` и артефакты `bin/obj` в git не входят.

**Финальная проверка:**
- [ ] **Step 1: Написать `DetailWindow` и подключить открытие деталей.**
- [ ] **Step 2: Полный прогон тестов**

Run: `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`
Expected: все passed.

- [ ] **Step 3: Release-сборка и проверка «одного exe»**

Run: `.\.dotnet\dotnet.exe build src\CertUi\CertUi.csproj -c Release`
Expected: в `src\CertUi\bin\Release\net472\` есть `CertUi.exe`; скопировать **только** `CertUi.exe` в чистый временный каталог, запустить, дождаться появления окна (процесс жив 2+ с), закрыть `CloseMainWindow()`, дождаться выхода; проверить, что в этом каталоге появился `config.json` и процесс завершился без ошибок.
Expected: exe запускается из пустого каталога без dll рядом; `config.json` создаётся рядом с exe; время от `Start-Process` до запуска процесса — доли секунды/секунда.

- [ ] **Step 4: Живая проверка ядра на реальной сети** (Windows PowerShell 5.1, без внешней сети в тестах):

```powershell
powershell.exe -NoProfile -Command "$asm=[Reflection.Assembly]::LoadFrom('F:\opencode\project\certui\src\CertUi\bin\Release\net472\CertUi.exe'); [CertUi.Core.Probe]::Run('example.com',443,[CertUi.Core.PortMode]::Tls).Status; [CertUi.Core.Probe]::Run('smtp.gmail.com',587,[CertUi.Core.PortMode]::Smtp).Status; [CertUi.Core.Probe]::Run('imap.gmail.com',993,[CertUi.Core.PortMode]::Tls).Status"
```
Expected: статусы `Ok`/`Intercepted` (на машине с Kaspersky — `Intercepted`), без исключений; для gmail 587 STARTTLS — `Ok`/`Intercepted`; проверить, что у результата обычного TLS-сервера (например `example.com:443`) `Chain.Count >= 2` (полная цепочка) — вывести `Chain.Count` и `Cert.Issuer`/`Cert.Cn`. Если PowerShell не может загрузить exe — проверить те же вызовы временным консольным проектом/скриптом или через запуск GUI; зафиксировать способ в отчёте.

- [ ] **Step 5: Commit** `git add src/CertUi README.md; git commit -m "add certificate details window, readme and finalize net472 build"`

---

## Self-review (заполнено автором плана)

- Покрытие спеки: §2 цели → Tasks 2–6 (ядро/порт/перехват, конфиг с Python-совместимостью, таблица/сводка/цвета/сортировка, детали/копирование, один exe/README); §3 не-цели не реализуются.
- Согласованность имён: `PortSpec`, `PortMode`, `CertStatus`, `CertInfo`, `ChainItem`, `ProbeResult`, `PortModes`, `Presets.InterceptMarkers`, `HostParser`, `Classification`, `DetailsFormatter`, `ConfigStore`/`AppConfig`, `Probe.Run`, `StatusPalette`, `Summary`, `ResultRow`, `DetailWindow` — едины по задачам.
- Review Focus покрыт: хост-мусор и `foo::bar` — `HostParserTests`; враждебные серверы и побайтовое чтение — `ProbeTests` 4–6; сертификаты без CN/кириллица/просрочка/самоподписанный с чужим именем — `ProbeTests` 9–13, `ClassificationTests`; конфиг — `ConfigTests`; UI-порядок/сортировка/закрытие — устройство `ResultRow`/`ItemsSource` (детали берутся из `ResultRow.Result`, не из индекса), guarded `_closed`, `Summary` тесты.
- Решения builder-check внесены в спеку: Python-совместимый snake_case `config.json`; приоритет NameMismatch над Untrusted; обычная цепочка — из callback Schannel, custom-roots — своя цепочка; тест цепочки — 2 элемента (лист + корень).
