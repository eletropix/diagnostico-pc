# Componentes de terceiros / Third-party components

O Diagnóstico PC inclui (embutidos no executável) os seguintes componentes, que mantêm as suas licenças:

| Componente | Ficheiro | Licença | Origem |
|---|---|---|---|
| LibreHardwareMonitorLib | `libs/LibreHardwareMonitorLib.dll` | MPL-2.0 ([libs/MPL-2.0.txt](libs/MPL-2.0.txt)) | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core, DiskInfoToolkit, RAMSPDToolkit | `libs/BlackSharp.Core.dll`, `libs/DiskInfoToolkit.dll`, `libs/RAMSPDToolkit-NDD.dll` | MPL-2.0 (dependências do LibreHardwareMonitor) | https://github.com/Blacktempel |
| HidSharp | `libs/HidSharp.dll` | Apache-2.0 | http://www.zer7.com/software/hidsharp |
| System.Buffers, System.Memory, System.Numerics.Vectors, System.Runtime.CompilerServices.Unsafe | `libs/System.*.dll` | MIT (.NET Foundation) | https://github.com/dotnet/runtime |
| smartctl 7.5 (smartmontools) | `tools/smartctl.exe` | GPL-2.0-or-later | https://www.smartmontools.org (código-fonte: https://github.com/smartmontools/smartmontools) |

O `smartctl` é usado como programa separado (é extraído e executado para ler o SMART dos discos); não é ligado ao código da aplicação.

O driver PawnIO (temperaturas do CPU) não está incluído: a aplicação oferece instalá-lo a partir do winget (https://pawnio.eu).
