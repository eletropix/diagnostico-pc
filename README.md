# Diagnóstico PC

**Aplicação gratuita e de código aberto para diagnosticar e reparar computadores Windows**, feita para lojas de assistência técnica.
Testa o hardware (stress de CPU, memória, GPU, discos, bateria, periféricos), verifica o estado do Windows, faz manutenção, cópias de segurança e pós-formatação, e cria **relatórios para o cliente**.

> 🇬🇧 [English below](#english)

![Início](docs/inicio.png)

## Transferir

Na página [**Releases**](../../releases/latest), descarregue `Diagnostico_PC_1.0.zip`, extraia e abra `Diagnostico PC.exe`. Não precisa de instalação: também corre a partir de uma pen.

- Windows 10 ou 11 de 64 bits.
- Recomenda-se abrir como **administrador** (sem isso faltam sensores, SMART completo, manutenção e drivers). A aplicação pergunta ao abrir.
- O programa não tem assinatura digital: se o Windows mostrar "O Windows protegeu o computador", carregue em **Mais informações › Executar mesmo assim**.

## O que faz

**Testes de hardware**
- Teste completo (Rápido, Normal, Intensivo) e burn-in de várias horas, com paragem automática por temperatura e caixa-preta.
- CPU, memória RAM, GPU e VRAM, discos (leitura, escrita, superfície, SMART e autoteste), motherboard (tensões, ventoinhas, erros WHEA), bateria e carregador.
- Periféricos: teclado e rato, ecrã, ecrã tátil, som e microfone, webcam, Wi-Fi, Bluetooth, portas USB (com velocidade da pen por porta), pens e cartões falsificados.

**Diagnóstico do Windows**
- Estado do Windows: ativação, Office, drivers, atualizações, espaço, Secure Boot (com o modo UEFI/legado e GPT/MBR), TPM, BitLocker, antivírus, pilha da BIOS.
- Arranque (tempo da BIOS e do Windows, o que atrasa) e fiabilidade (Monitor de fiabilidade, 30 dias).
- Discos: TRIM, AHCI, alinhamento a 4K, ligação PCIe/SATA e vida restante estimada do SSD.
- Segurança e malware, eventos, ecrãs azuis (dumps), sensores e "suspeita principal" da avaria.

**Reparar e otimizar**
- Manutenção do Windows (DISM, SFC, chkdsk, otimização), limpeza do disco, espaço em disco, programas no arranque, programas instalados, rede e impressoras.

**Dados, cliente e relatórios**
- Cópia de segurança dos dados do cliente (com redes Wi-Fi, impressoras e chave do BitLocker) e pós-formatação (repor dados, programas base com winget).
- Diagnóstico de entrada guiado, relatório final e de entrega (HTML/PDF) com o nome, contacto e logótipo da sua empresa no cabeçalho, envio por e-mail, histórico por máquina, sugestões de upgrade e verificação do Windows 11.
- Português e inglês, tema escuro e claro.

| Teste completo | Estado do Windows | Arranque e fiabilidade |
|---|---|---|
| ![Teste completo](docs/teste-completo.png) | ![Estado do Windows](docs/estado-windows.png) | ![Arranque](docs/arranque.png) |

O manual completo está em [LEIA-ME.txt](LEIA-ME.txt).

## Compilar

Não é preciso Visual Studio. É preciso o [.NET SDK](https://dot.net) (dele vem o compilador C#); a aplicação usa o .NET Framework 4.x que já vem com o Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1        # -> out\Diagnostico PC.exe
```

As bibliotecas (`libs/`), o `smartctl` (`tools/`) e o motor nativo (`out/pixcore.dll`, código em `native/`) ficam embutidos no executável.

## Estrutura

| Pasta | Conteúdo |
|---|---|
| `src/` | Aplicação (WinForms, C# 7.3) |
| `src/Lang.cs`, `src/LangEn.cs` | Tradução português → inglês |
| `native/` | Motor nativo dos testes de stress (C) |
| `libs/` | LibreHardwareMonitor e dependências |
| `tools/` | smartctl (smartmontools) |
| `docs/` | Imagens deste README |

## Aviso

Os testes de stress põem o computador em carga máxima: aquecem o CPU, a gráfica e a fonte. Faça cópia dos dados antes de testar equipamentos com avaria. Use por sua conta e risco: veja a [licença](LICENSE).

As bibliotecas de terceiros mantêm as suas licenças: veja [THIRD-PARTY.md](THIRD-PARTY.md).

## Licença

[MIT](LICENSE) © 2026 [EletroPix](https://eletropix.pt)

## Apoiar

A aplicação é gratuita. Se lhe é útil e quiser apoiar o desenvolvimento:

[![Apoiar no Ko-fi](https://img.shields.io/badge/Apoiar%20no-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white)](https://ko-fi.com/eletropix)

https://ko-fi.com/eletropix

---

## English

**Free, open-source app to diagnose and repair Windows computers**, made for repair shops. It tests the hardware (CPU, memory, GPU, disk, battery and peripheral stress tests), checks the state of Windows, runs maintenance, backups and post-install, and creates **reports for the customer**. The interface is available in Portuguese and English (PT/EN button at the top).

**Download:** get `Diagnostico_PC_1.0.zip` from [Releases](../../releases/latest), extract it and run `Diagnostico PC.exe` (Windows 10/11 64-bit, no install, works from a USB drive). Running as administrator is recommended. The program is not digitally signed: if SmartScreen warns, choose **More info › Run anyway**.

**Build:** install the [.NET SDK](https://dot.net) and run `powershell -ExecutionPolicy Bypass -File build.ps1`.

**Warning:** stress tests push the computer to full load. Back up data before testing faulty machines. Use at your own risk.

Licensed under [MIT](LICENSE). Third-party libraries keep their own licences ([THIRD-PARTY.md](THIRD-PARTY.md)).

**Support:** the app is free. If it helps you, you can support the work at [ko-fi.com/eletropix](https://ko-fi.com/eletropix). Thank you!

Developed by [EletroPix.pt](https://eletropix.pt)
