# 🚀 SE-SyncLauncher — Space Engineers Sync Launcher

Aplicação Companion/Launcher em C# (.NET 8) para gerenciar, sincronizar (via Git) e auto-carregar saves do **Space Engineers** de forma assíncrona entre dois jogadores.

O launcher automatiza todo o fluxo: baixa as alterações do repositório Git, extrai os saves para a pasta do jogo, inicia o Space Engineers via Steam, detecta mudanças feitas durante a sessão e envia as alterações de volta para o repositório.

---

## ✨ Funcionalidades

| Funcionalidade | Descrição |
|---|---|
| **Sincronização Git** | Pull no início da sessão, push ao final — commits automáticos com timestamp |
| **Gerenciamento de Saves** | Extração ZIP para a pasta do jogo, compressão das modificações de volta |
| **Multiplayer Automático** | Edição do `Sandbox.sbc` para configurar `OnlineMode = FRIENDS` e `MaxPlayers = 2` |
| **Lançamento via Steam** | Inicia o jogo via `steam://rungameid/244850` com monitoramento do processo |
| **Detecção de Steam ID** | Leitura automática via Registro Windows (`HKEY_CURRENT_USER`) com fallback via `loginusers.vdf` |
| **Backup com Versionamento** | Até 20 versões por save, rotação circular automática, restauração da versão mais recente |
| **Logging Completo** | Log em arquivo (`launcher.log`) com rotação de 5 MB + console colorido por nível |
| **Modo Silent** | Flag `--silent` para execução headless sem prompts interativos |
| **Validação Robusta** | Verifica repositório Git, diretórios de save e configuração antes de executar |
| **Configuração Externalizada** | Tudo configurável via `appsettings.json` |

---

## 🏗️ Arquitetura

```
[ Program.cs ] (Orquestrador do Fluxo)
      │
      ├── [ GitService.cs ]      ─── Gerencia pull, commit e push via Git
      ├── [ SaveManager.cs ]     ─── Modifica XML (Sandbox.sbc) e gerencia ZIPs
      ├── [ GameLauncher.cs ]    ─── Inicia o SE via Steam e monitora o processo
      ├── [ FileHelper.cs ]      ─── Backup, compressão, extração e detecção de mudanças
      ├── [ SteamHelper.cs ]     ─── Detecta Steam ID (Registro Windows + VDF)
      ├── [ LogHelper.cs ]       ─── Logging em arquivo + console
      └── [ LauncherConfig.cs ]  ─── Modelo de configuração com validação
```

### Fluxo de Execução

1. Carrega configuração do `appsettings.json`
2. Detecta Steam ID automaticamente
3. Valida ambiente (Git, repositório, diretórios)
4. Executa `git pull` para sincronizar saves remotos
5. Extrai saves (ZIP → pasta do jogo) com backup automático do save local
6. Configura saves para multiplayer (Sandbox.sbc)
7. Inicia Space Engineers via Steam e monitora o processo
8. Ao fechar o jogo, detecta saves modificados
9. Compacta alterações (pasta do jogo → ZIP)
10. Cria commit e executa `git push`

---

## 📋 Pré-requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Git](https://git-scm.com/) instalado e configurado no PATH do Windows
- [Space Engineers](https://store.steampowered.com/app/244850) instalado via Steam
- Windows (o launcher usa APIs Windows para detecção de Steam ID)

---

## ⚙️ Configuração

Edite o arquivo `SE-SyncLauncher/appsettings.json` com suas informações:

```json
{
  "LauncherConfig": {
    "SteamId64": "76561198012345678",
    "RepoPath": "C:\\SE_Sync_Repo",
    "SaveWorldName": "MeuMundoCoop",
    "GitBranch": "main",
    "BackupEnabled": true,
    "BackupRetentionDays": 7
  }
}
```

| Propriedade | Descrição |
|---|---|
| `SteamId64` | Seu Steam ID 64 (17 dígitos começando com 7656). Se não souber, o launcher tenta detectar automaticamente |
| `RepoPath` | Caminho local do repositório Git que armazena os saves |
| `SaveWorldName` | Nome da pasta do save (usado no auto-load e backup) |
| `GitBranch` | Branch do Git para sincronização |
| `BackupEnabled` | Ativa backup automático antes de extrair saves |
| `BackupRetentionDays` | Dias para manter backups antigos |

### Como encontrar seu Steam ID 64

1. Abra o Steam e vá ao seu perfil
2. Clique com botão direito na página → "Copiar URL da página"
3. A URL contém seu Steam ID. Se for um vanity URL (ex: `steamcommunity.com/id/seunome`), use um site como [steamid.io](https://steamid.io) para converter
4. Alternativamente, execute o launcher que ele tenta detectar automaticamente

---

## 📁 Estrutura de Diretórios

### Repositório Git (Servidor de Saves)

```
C:\SE_Sync_Repo\
├── Saves/
│   ├── MeuMundoCoop.zip
│   └── OutroSave.zip
└── .backups/              (criado automaticamente)
    ├── MeuMundoCoop_v001
    ├── MeuMundoCoop_v002
    └── ...
```

### Dados do Jogo (Local)

```
%APPDATA%\SpaceEngineers\Saves\<STEAM_ID_64>\
└── MeuMundoCoop\
    ├── Sandbox.sbc
    └── ...
```

---

## 🚀 Como Usar

```bash
# Execução normal
dotnet run --project SE-SyncLauncher

# Modo silent (sem prompts interativos, útil para scripts/atalhos)
dotnet run --project SE-SyncLauncher -- --silent
```

O launcher exibe logs detalhados no console e também escreve em `launcher.log` no diretório de execução.

---

## 🎮 Guia de Gameplay Assíncrona

### Uso Obrigatório de Cryo Chambers

Sempre que você ou seu amigo forem fechar o jogo, entrem em uma **Cryo Chamber** abastecida com Energia e Oxigênio. Isso garante que seu personagem fique protegido enquanto o outro joga no modo assíncrono.

### Evitando Conflitos no Git

Como a sincronização é assíncrona, combinem de **não jogar no mesmo save ao mesmo tempo offline** para evitar merge conflicts nos arquivos `.zip`.

---

## 🛠️ Tecnologias

- **.NET 8** (Console Application, Windows-only)
- **Microsoft.Extensions** (Configuration, Logging)
- **System.IO.Compression** (ZipFile)
- **System.Xml.Linq** (Edição de Sandbox.sbc)
- **Git CLI** (Comandos nativos via Process)

---

## 📄 Licença

Este projeto é fornecido para uso pessoal e educacional. Space Engineers é propriedade da Keen Software House.