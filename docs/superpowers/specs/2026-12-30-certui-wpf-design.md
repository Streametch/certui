# certui на C#/WPF (.NET Framework 4.7.2) — дизайн

Дата: 2026-12-30
Статус: подход согласован с заказчиком (стек как у vmPing — C# WPF net472, табличный UI
сохраняем, плиточный интерфейс не делаем). Ожидает builder-check и утверждения.

## 1. Зачем

Текущий certui на Python + PySide6 упакован PyInstaller onefile: exe ~50 МБ,
запуск 2–5 с (распаковка во временную папку), на Python 3.11 недоступна полная
цепочка сертификатов. Нужно перейти на стек, аналогичный vmPing (R-Smith/vmPing):
**C# + WPF + .NET Framework 4.7.2**, один лёгкий exe без установщика, который
использует встроенный в Windows .NET Framework и запускается мгновенно.

Пользовательский сценарий и табличный интерфейс сохраняются как в Python-версии.

## 2. Цели

- WPF-приложение `CertUi.exe` под `net472`, один exe без дополнительных dll рядом
  (никаких NuGet-зависимостей в рантайме), запуск ~0,1–0,3 с, размер порядка
  сотен КБ.
- Сохранить функциональность и поведение Python-версии:
  - ввод доменов списком (запятая/пробел/перенос), нормализация (схема, порт,
    путь, регистр, завершающая точка, IDN, IPv4/IPv6), дубликаты убираются;
  - порты: 443/465/993/995 — TLS; 587/25 — SMTP STARTTLS; 143 — IMAP STARTTLS;
    110 — POP3 STARTTLS; свой порт с выбором режима;
  - таблица: Домен, Порт, Режим, Статус, Дней, Действителен до, Издатель, CN;
    сортировка по клику; цвета строк по статусу; «Проверка…» во время работы;
  - статусы и их приоритет: перехват (по Issuer листа/цепочки), просрочен,
    имя не совпадает, нет доверия, истекает скоро (<30 дней), ОК, ошибка;
  - перехват антивирусом/прокси определяется по `INTERCEPT_MARKERS` только по
    Issuer, с отдельным признаком доверия: «Перехват (Kaspersky)» /
    «Перехват (Kaspersky, нет доверия)»;
  - двойной клик (и Enter) по строке открывает окно деталей: subject, issuer,
    CN, сроки, дней осталось, серийный номер, SHA-256, SAN, TLS-версия/шифр,
    полная цепочка, ошибки/перехват; кнопка «Копировать сведения»;
  - параллельные проверки (до 8 одновременно), таймаут 5 с, UI не блокируется;
    поля и кнопка блокируются на время проверки;
  - конфиг `config.json` рядом с exe (фолбэк `%APPDATA%\certui\config.json`):
    домены, выбранные порты, свой порт/режим, геометрия окна; запись атомарная,
    битый/отсутствующий конфиг → значения по умолчанию.
- Полная цепочка сертификатов через `X509Chain` (в отличие от Python 3.11).
- Автотесты ядра на xUnit (без внешней сети — локальные TLS/STARTTLS-серверы).

## 3. Не-цели

- Никакого плиточного интерфейса в стиле vmPing, избранного, Multi-Input,
  тем оформления, алиасов, трея, уведомлений, мониторинга по таймеру,
  истории, экспорта — прежний согласованный объём.
- Нет установщика, автообновления, портативности на Linux/macOS.
- Не трогаем и не удаляем Python-версию: она остаётся в ветке `feat/certui`.
- Не добавляем внешние NuGet-пакеты в рантайм приложения (только dev-пакеты
  для тестов и reference assemblies для сборки net472).

## 4. Подходы

1. **C# + WPF, `net472`, один проект приложения (выбран).** Как vmPing: exe
   без зависимостей, мгновенный старт, работает на Windows 10/11 «из коробки»
   (4.7.2+ встроен). Ядро лежит в отдельных файлах/неймспейсе `CertUi.Core` того
   же проекта (отдельная сборка dll ломала бы «один exe»); тесты ссылаются на
   exe-проект. Для сборки ставим .NET SDK локально в `.dotnet/` и пакет
   `Microsoft.NETFramework.ReferenceAssemblies.net472` (PrivateAssets=all).
2. **C# + WPF, `net10.0-windows`.** Современнее, но framework-dependent exe
   требует .NET Desktop Runtime 10 на других машинах, а self-contained
   раздувается до ~150 МБ — теряется главное преимущество. Отпадает.
3. **Оставить PySide6.** Проблемы со стартом/размером и цепочкой сохраняются.
   Отпадает.

Риск выбранного подхода: сборка WPF под net472 современным `dotnet build`
может потребовать нюансов (reference assemblies, WindowsDesktop targets). Он
снимается первой задачей плана — «hello world» WPF net472 должен собраться и
запуститься до написания логики; если не заведётся, останавливаемся и
возвращаемся к выбору (Build Tools или другой target), не тратя работу впустую.

## 5. Архитектура

```
certui/                       (репозиторий, ветка feat/wpf от main; Python — в feat/certui)
  CertUi.sln
  .gitignore                  # .dotnet/, bin/, obj/, TestResults/, *.user
  src/CertUi/
    CertUi.csproj             # net472, WinExe, UseWPF; единственный проект приложения
    App.xaml / App.xaml.cs
    MainWindow.xaml / .cs     # главное окно (таблица)
    DetailWindow.xaml / .cs   # окно деталей
    Core/                     # без WPF-зависимостей, namespace CertUi.Core
      Models.cs               # PortMode, PortSpec, CertStatus, CertInfo, ChainItem,
                              # ProbeResult, ModeLabels, PresetPorts, InterceptMarkers
      HostParser.cs           # NormalizeHost, ParseHosts, CollectPorts
      Classification.cs       # DaysLeft, DetectInterception, ClassifyStatus, StatusText
      Probe.cs                # Probe() — TcpClient + SslStream + STARTTLS + X509Chain
      Config.cs               # AppConfig, Normalize, Load, Save, DefaultConfigPath
      DetailsFormatter.cs     # FormatDetails(ProbeResult) -> string
  tests/CertUi.Tests/
    CertUi.Tests.csproj       # net472, xUnit, ProjectReference -> src/CertUi
    HostParserTests.cs, ClassificationTests.cs, ConfigTests.cs,
    DetailsFormatterTests.cs, ProbeTests.cs, TestCerts.cs, TestServers.cs
  docs/superpowers/...
```

### 5.1. Ядро

- **Модели.** `enum PortMode { Tls, Smtp, Imap, Pop3 }`,
  `class PortSpec { int Port; PortMode Mode; }` (значимое равенство),
  `enum CertStatus { Intercepted, Expired, NameMismatch, Untrusted, Soon, Ok, Error }`,
  `CertInfo` (Subject, Issuer, NotBefore, NotAfter, Serial, Sha256, San, Cn),
  `ChainItem` (Subject, Issuer, NotBefore, NotAfter), `ProbeResult` (Host, Port,
  Mode, Status, Error, Cert, Chain, DaysLeft, Trusted, VerifyError, Intercepted,
  InterceptedBy, TlsVersion, Cipher, CheckedAt). Даты — `DateTimeOffset` в UTC.
  `ModeLabels`: tls→«TLS», smtp→«SMTP STARTTLS», imap→«IMAP STARTTLS»,
  pop3→«POP3 STARTTLS». `PresetPorts` — тот же порядок: 443, 465, 993, 995,
  587, 25, 143, 110. `InterceptMarkers` — тот же список: kaspersky/касперск →
  Kaspersky, eset → ESET, avast → Avast, avg → AVG, bitdefender → Bitdefender,
  dr.web/drweb → Dr.Web, доктор веб → Доктор Веб, adguard → AdGuard.
- **HostParser.** Точный перенос правил Python-версии плюс исправление
  найденной ревьюером мелочи: строка с несколькими `:` без скобок валидна
  только как IPv6 (`IPAddress.TryParse`), иначе `null`. IDN кодируется через
  `new IdnMapping().GetAscii(...)` (для ASCII-имён без изменений). Запрещённые
  символы: пробельные, `/`, `\`, `@`. `ParseHosts` режет по `[,\s]+`, сохраняет
  порядок, убирает дубликаты. `CollectPorts` — предустановки в порядке
  `PresetPorts` + свой порт (переопределяет режим предустановки с тем же портом).
- **Classification.** `DaysLeft = floor((notAfter - now).TotalDays)`;
  `DetectInterception(issuer, chain)` — только Issuer листа и элементов
  цепочки, case-insensitive подстрока, первый маркер; `ClassifyStatus` —
  приоритет: intercepted → expired (days<0) → name mismatch (`verifyError`
  содержит hostname mismatch / ip address mismatch / not valid for) → untrusted
  (`verifyError` не пуст) → soon (`days < 30`) → ok; `StatusText` — русские
  подписи как в Python.
- **Config.** Формат `config.json` — **совместимый с Python-версией** (snake_case),
  чтобы существующие домены и порты не потерялись при переходе: `version=1`,
  `hosts` (string), `selected_ports` (список int), `custom_port` (int или
  `null`; `null` = свой порт выключен, отдельного флага нет), `custom_mode`
  (строка `tls`/`smtp`/`imap`/`pop3`), плюс новые поля геометрии WPF:
  `window_width`, `window_height`, `window_left`, `window_top` (double) и
  `window_maximized` (bool). Старое `window_geometry` (Qt-строка) игнорируется.
  Сериализация — `JavaScriptSerializer` (`System.Web.Extensions`, входит в
  .NET Framework), без NuGet; сохранение пишет словарь с ключами в нижнем
  регистре, загрузка читает ключи без учёта регистра (принимает и PascalCase).
  `Normalize` отбрасывает невалидные значения (порты 1..65535, режим из
  списка, числа конечны), `Load` при любой ошибке возвращает значения по
  умолчанию. `DefaultConfigPath`: каталог exe
  (`AppDomain.CurrentDomain.BaseDirectory`), если в него можно записать пробный
  файл, иначе `%APPDATA%\certui\config.json`. `Save`: нормализация, запись во
  временный файл в том же каталоге, затем `File.Replace`/`File.Move`; исключения
  пробрасываются (UI их глотает).
- **DetailsFormatter.** `FormatDetails(ProbeResult)` — тот же русский
  многострочный текст, что в Python-версии (домен:порт, режим, статус, ошибки,
  перехват, TLS, поля сертификата, «Цепочка:» со всеми элементами, либо
  «Сертификат не получен»).

### 5.2. Проверка (`Probe.cs`)

- `ProbeResult Probe(string host, int port, PortMode mode, TimeSpan? timeout =
  null, DateTimeOffset? now = null, X509Certificate2Collection customTrustRoots =
  null)` — синхронный, таймаут по умолчанию 5 с, **никогда не бросает
  исключений** (любая ошибка → `CertStatus.Error` с русским текстом). В UI
  вызывается из `Task.Run`, параллелизм ограничивается `SemaphoreSlim(8)`.
- TCP: `TcpClient`; подключение с таймаутом (`BeginConnect` + ожидание);
  `NetworkStream.ReadTimeout/WriteTimeout = timeout`.
- STARTTLS (`Smtp`/`Imap`/`Pop3`): синхронный диалог по тем же правилам, что в
  Python (SMTP: 220 → `EHLO certui` → многострочный 250 → `STARTTLS` → 220;
  IMAP: `* OK` → `a001 STARTTLS` → `a001 OK`; POP3: `+OK` → `STLS` → `+OK`).
  Чтение строк — побайтово до `\n` (без буферизующего StreamReader, чтобы не
  захватить байты TLS), декодирование UTF-8 с заменой, ответы сервера
  очищаются от управляющих символов. Отказы/таймауты/обрыв → русские ошибки:
  «Сервер отклонил STARTTLS (…)», «Таймаут …», «Соединение закрыто сервером»,
  «Не удалось подключиться: …», «Ошибка TLS: …».
- TLS: `SslStream(networkStream, false, validationCallback)` +
  `AuthenticateAsClient(host, null, SslProtocols.None, false)`. Колбэк
  запоминает лист, `X509Chain` и `SslPolicyErrors` и возвращает `true`, чтобы
  рукопожатие завершилось даже при недоверии/просрочке/несовпадении имени —
  классификацию делаем сами, сертификат показываем всегда.
  - Доверие: без `customTrustRoots` — `policyErrors == SslPolicyErrors.None`;
    с `customTrustRoots` (для тестов) — своя проверка: `X509Chain` с
    `TrustMode = CustomRootTrust`, `CustomTrustStore = customTrustRoots`,
    `RevocationMode = NoCheck`; имя проверяется по `RemoteCertificateNameMismatch`
    от Schannel (плюс для IP — по IP SAN). `RevocationMode = NoCheck` и в
    обычном режиме (как Python ssl по умолчанию).
  - `VerifyError`: **приоритет у несовпадения имени**. Если Schannel выставил
    `RemoteCertificateNameMismatch` (даже вместе с ошибкой цепочки, как у
    самоподписанного сертификата с чужим CN) — «Hostname mismatch, certificate
    is not valid for '<host>'» (или «IP address mismatch, …» для IP). Иначе при
    ошибке цепочки — «Ошибка цепочки: <статусы X509Chain>». При доверии — null.
    Это совпадает с порядком статусов (name_mismatch раньше untrusted) и с
    классификацией Python-версии.
  - Цепочка: в обычном режиме используется `X509Chain`, который Schannel передал
    в validation-callback (он уже построен по системной политике и содержит
    промежуточные сертификаты, присланные сервером/найденные Schannel);
    повторного построения/сетевых запросов после рукопожатия нет. В режиме
    `customTrustRoots` (тесты) строится свой `X509Chain` с `CustomRootTrust` и
    `RevocationMode = NoCheck`, `UrlRetrievalTimeout = 2s`, промежуточные из
    цепочки Schannel добавляются в `ExtraStore`; его `ChainElements`
    используется и для доверия, и для отображения. `ChainElements` → `ChainItem`
    (Subject, Issuer, NotBefore, NotAfter); если цепочка пуста — `[лист]`.
  - SNI: `AuthenticateAsClient(host, …)`; для IP-литерала SNI не отправляется
    (поведение .NET/Schannel; проверяется тестом с SNI-колбэком сервера, если
    доступно в net472, иначе тест фиксирует успешную проверку IP SAN).
  - TLS-версия: `SslProtocol` → «TLS 1.2»/«TLS 1.3» и т.п.; шифр:
    `CipherAlgorithm` + `CipherStrength` (например, «AES 256»).
- После рукопожатия: `CertInfo` из листа (Subject/Issuer через
  `X500DistinguishedName.Name`/RFC-формат, CN — первый OID 2.5.4.3, SAN — DNS и
  IP из расширения, Serial — hex верхним регистром, SHA-256 —
  `GetCertHashString(HashAlgorithmName.SHA256)`), `DaysLeft`, `DetectedBy`,
  `ClassifyStatus`, `CheckedAt = now`, закрытие потока/сокета.
- Разбор сертификата и цепочки обёрнут в try/catch: повреждённые данные →
  `Error` «Ошибка разбора сертификата: …», без исключений наружу.

### 5.3. UI (WPF, XAML + code-behind)

- **MainWindow** (1100×600, заголовок «certui — проверка SSL-сертификатов»):
  - Строка 1: `Label "Домены:"` + `TextBox` (подсказка `example.com,
    mail.example.com` серым оверлеем; Enter запускает проверку).
  - Строка 2: `Порты:` + `CheckBox` для каждого порта из `PresetPorts`
    (tooltip — режим).
  - Строка 3: `CheckBox "Свой порт:"` + `TextBox` (только цифры, 1..65535,
    по умолчанию 8443) + `ComboBox` режимов + растяжка + `Button "Проверить"`.
  - Строка 4: `DataGrid` (только чтение, выделение строк, сортировка по клику):
    колонки `Домен, Порт, Режим, Статус, Дней, Действителен до, Издатель, CN`;
    `ItemsSource` — `ObservableCollection<ResultRow>`, где `ResultRow` хранит
    `ProbeResult`, отображаемые строки и кисть фона; привязка колонок к
    свойствам (не к физическим индексам — сортировка не ломает открытие
    деталей). Строка «Проверка…» до прихода результата.
    Цвета фона строк: ОК `#D9F2D9`, истекает `#FFF4C2`, перехват `#FFE0B2`,
    просрочен/не совпадает/нет доверия/ошибка `#F8D7DA`; текст тёмный.
    При ошибке в колонке «Статус» — `Ошибка: <error>`, tooltip строки —
    `error`/`verifyError`.
  - Строка 5: статусная строка `Проверено X из N · ОК a · Истекает b ·
    Ошибок c · Перехват d` + время `ЧЧ:ММ:СС` по завершении.
  - Двойной клик или Enter по строке → `DetailWindow` для `ProbeResult` этой
    строки.
- **Логика проверки.** По «Проверить»: `ParseHosts`/`CollectPorts`; если пусто —
  `MessageBox`; блокируются кнопка и поля ввода; таблица заполняется строками
  «Проверка…» в порядке домен × порт; для каждой пары запускается
  `Task.Run(() => Probe(...))` через `SemaphoreSlim(8)`; результат возвращается
  в UI-поток (`Dispatcher.Invoke`/`IProgress`), обновляет строку и статусную
  строку; когда все готовы — поля разблокируются, сортировка по умолчанию
  (домен по возрастанию, затем порт) применяется к коллекции, сохраняется
  конфиг, добавляется время. После завершения сортировка по клику доступна;
  во время проверки — отключена.
- **DetailWindow** (модальное, 760×560): заголовок `Сертификат: host:port`,
  `TextBox` только для чтения, многострочный, `Consolas`, текст из
  `FormatDetails`; кнопки «Копировать сведения» (`Clipboard.SetText`) и
  «Закрыть» (Esc).
- **Конфиг.** Загрузка при старте (домены, порты, свой порт/режим, размеры и
  позиция окна, maximized); сохранение при закрытии и по завершении проверки;
  ошибки записи игнорируются (приложение не падает).
- **Сборка**: `dotnet build src/CertUi/CertUi.csproj -c Release` →
  `src/CertUi/bin/Release/net472/CertUi.exe`; рядом не должно быть
  обязательных dll (только exe/pdb). README описывает запуск, сборку, тесты,
  конфиг, ограничения (net472, TLS 1.2/системные настройки Schannel).

## 6. Тестирование

- xUnit-проект `tests/CertUi.Tests` (net472, ссылается на `CertUi.csproj`):
  - HostParser: все случаи Python-теста + `foo::bar`/`a:::b` → null.
  - Classification: дни, приоритеты, маркеры перехвата только по Issuer,
    русские подписи статусов.
  - DetailsFormatter: успешный результат с сертификатом и цепочкой; ошибка без
    сертификата; перехват.
  - Config: значения по умолчанию при отсутствии/битом json, нормализация
    невалидных полей, roundtrip, путь рядом с exe (BaseDirectory), фолбэк в
    APPDATA при недоступном каталоге (проверка через подменяемый путь/пробный
    каталог).
  - Probe (локальные серверы на loopback, без внешней сети; сертификаты
    генерируются `CertificateRequest` + `SubjectAlternativeNameBuilder`):
    1) trusted TLS OK (поля сертификата, TLS-версия, дни);
    2) untrusted показывает сертификат и verify_error;
    3) STARTTLS smtp/imap/pop3 OK (параметризовано);
    4) отказ STARTTLS → ошибка «отклонил STARTTLS»;
    5) молчащий сервер → «Таймаут»;
    6) мусор/не-UTF-8 → ошибка без исключения;
    7) перехват Kaspersky trusted → Intercepted + «Перехват (Kaspersky)»;
    8) перехват Kaspersky untrusted → «Перехват (Kaspersky, нет доверия)»;
    9) просроченный → Expired, days < 0;
    10) несовпадение имени → NameMismatch;
    11) IP 127.0.0.1 без CN, SAN IP → OK;
    12) цепочка: CA → leaf, доверенный custom roots → Trusted и цепочка из
        2 элементов (лист + корень); полная многоуровневая цепочка проверяется
        на живом сервере в финальной проверке (локальный сервер в тестах
        отдаёт только лист);
    13) самоподписанный сертификат с чужим именем (без доверия) → NameMismatch
        (приоритет несовпадения имени над ошибкой цепочки).
  - Config: совместимость с Python-файлом (snake_case, `window_geometry`
    игнорируется), регистронезависимое чтение ключей, `custom_port=null` =
    выключен.
- UI-тесты: отдельного UI-фреймворка нет; логика строк/сводки по возможности
  вынесена в тестируемые классы; окно проверяется запуском exe и закрытием
  (`CloseMainWindow`) с проверкой, что `config.json` создан рядом с exe;
  живая проверка ядра на реальных доменах — через Windows PowerShell 5.1
  (`[Reflection.Assembly]::LoadFrom("CertUi.exe")` и вызов `Probe`) либо
  временным консольным скриптом, без внешней сети в автотестах.

## 7. Инструменты и окружение

- .NET SDK ставится локально в `F:\opencode\project\certui\.dotnet`
  (официальный `dotnet-install.ps1`, канал 10.0) — не требует прав
  администратора, каталог в `.gitignore`.
- NuGet: `Microsoft.NETFramework.ReferenceAssemblies.net472` (PrivateAssets=all)
  для сборки приложения; `xunit`, `xunit.runner.visualstudio`,
  `Microsoft.NET.Test.Sdk` — только для тестового проекта.
- Сборка и тесты: `.\.dotnet\dotnet.exe build src\CertUi\CertUi.csproj -c Release`,
  `.\.dotnet\dotnet.exe test tests\CertUi.Tests\CertUi.Tests.csproj`.
- Python-версия и её ветка `feat/certui` не изменяются.

## 8. Критерии готовности

- `CertUi.exe` собирается под net472, запускается без установленного .NET SDK
  и без dll рядом (кроме системных .NET Framework), процесс стартует быстро.
- Ввод домена, выбор портов, «Проверить» → таблица заполняется по всем портам;
  реальная проверка example.com/IMAP/SMTP STARTTLS работает, ошибки отдельных
  портов не ломают остальные строки; перехват Kaspersky помечается.
- Двойной клик/Enter открывает детали с полной цепочкой; копирование работает.
- Сортировка не ломает соответствие строки и сертификата; порядок по умолчанию —
  домен/порт по возрастанию.
- Домены, порты и геометрия окна сохраняются в `config.json` рядом с exe.
- Все xUnit-тесты проходят; внешняя сеть для тестов не нужна.
