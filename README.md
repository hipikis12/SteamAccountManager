# Steam Account Manager v0.7.0
Aplicativo desktop WPF para Windows para organizar registros de contas próprias. Interface em português, pesquisa, edição, e-mail associado, notas e estado do Steam Guard informado manualmente. Não é um criador automatizado de contas.

## Executar
Instale o SDK .NET 10 e o runtime Microsoft Edge WebView2. Abra `SteamAccountManager.csproj` no Visual Studio ou execute `dotnet run --project SteamAccountManager.csproj` no Windows. O WebView2 exibe apenas ajuda oficial; cadastro e login são realizados no navegador externo.

## Cofre e migração
Na primeira abertura, crie uma senha mestra de pelo menos 12 caracteres (prefira uma frase longa, única e aleatória). Os registros são guardados em `%LOCALAPPDATA%/SteamAccountManager/accounts.db`. O SQLite contém um único snapshot autenticado e criptografado (BLOB), não colunas de dados pessoais em texto puro. As consultas e os filtros ocorrem em memória após desbloqueio. O cofre usa AES-256-GCM, nonce aleatório de 96 bits e PBKDF2-SHA256 com 600.000 iterações e salt aleatório de 128 bits. A chave é descartada ao bloquear ou fechar o aplicativo. O backup `.sbackup` é criptografado no mesmo formato e abre em outro computador com a senha correspondente. Não há recuperação da senha. A restauração substitui registros somente após confirmação; antes disso crie uma cópia de segurança. Importe o JSON v0.1 pelo botão correspondente; o arquivo antigo permanece intacto e em texto puro até você removê-lo. O backup não inclui cookies, senhas, códigos, tokens, credenciais de e-mail nem segredos Steam Guard. Não coloque esses dados nas notas.

## Testes
Execute `dotnet run --project Tests/VaultTests.csproj -c Release`. Os testes verificam round-trip, ausência de apelido em texto puro, senha incorreta, adulteração, nonce novo e proteção do arquivo existente contra dados inválidos. O workflow do GitHub Actions executa os testes antes da compilação e gera um artefato Windows x64 (requer runtime .NET Desktop 10 e WebView2). A versão não foi compilada nem testada em Windows no ambiente de autoria. Não houve auditoria de segurança; o bloqueio por inatividade é suspenso durante diálogos modais, e a memória do processo pode manter strings temporárias. Não use informações críticas antes de validar o aplicativo.

## Escopo
Sem criação automatizada de e-mails ou contas Steam, captura de códigos de verificação, ativação automatizada de Steam Guard ou armazenamento de segredos. A integração de autenticadores não faz parte desta versão.

## Atomic Mail (v0.3)
Consulta manual, somente leitura dos metadados de até 20 mensagens de uma caixa existente e autorizada. Não abre mensagens, não extrai códigos ou links, não cria caixas e não automatiza cadastro ou confirmação de contas. A janela mostra o e-mail informado no registro selecionado apenas como referência, sem verificar a identidade da caixa (a persistência opcional do vínculo foi adicionada na v0.5). Na v0.3, a pasta era selecionada em cada abertura; na v0.5, a referência pode ser salva. Os tokens e as mensagens não são incluídos em backups.

1. Instale Node.js com npm a partir de uma fonte confiável.
2. Prepare o CLI manualmente em uma sessão PowerShell: `npx --package=@atomicmail/agent-skill atomicmail --help`. Confira a versão e procedência do pacote antes de autorizar a instalação. O aplicativo usa o cache do npx com `--offline --no`, sem instalar pacotes automaticamente. Esses parâmetros se referem ao npm, não impedem a conexão JMAP com Atomic Mail.
3. Abra o cofre, selecione um registro e clique em Caixa Atomic Mail. Selecione a pasta de credenciais existente (normalmente `%USERPROFILE%/.atomicmail`) e o `node.exe` da instalação confiável, se necessário.
4. Clique em Consultar mensagens. O resultado fica em memória até fechar a janela ou iniciar outra consulta.

A integração segue a documentação em https://docs.atomicmail.ai/skill-install e utiliza `Email/query` e `Email/get` com os placeholders oficiais. Não foi testada com uma caixa real, nem compilada neste ambiente. O funcionamento depende da versão do CLI e da disponibilidade de Node.js, npm e WebView2 no Windows. Se a consulta falhar, confira o CLI manualmente antes de alterar configurações.

## Novidades v0.4.0
- Migração automática de `accounts.vault` para `accounts.db` na primeira abertura, usando a senha existente. O arquivo antigo permanece intacto. Se o banco existe, não há retorno automático ao cofre antigo; em caso de falha, preserve ambos e restaure a partir de um backup válido.
- Grupos opcionais, busca por apelido/e-mail/grupo, filtros por grupo e estado do Guard e indicadores locais (estado informado manualmente, não consultado na Steam).
- Bloqueio padrão após cinco minutos sem eventos de teclado/mouse no WPF, verificado a cada cinco segundos. O bloqueio fica suspenso enquanto um diálogo modal (inclusive Atomic Mail) está aberto e é reavaliado ao fechar; a interação no WebView2 pode não contar como atividade WPF. Feche diálogos e bloqueie manualmente antes de se afastar. O bloqueio descarta alterações não salvas do editor.
- Backup local em `%LOCALAPPDATA%/SteamAccountManager/backups`, histórico dos 30 mais recentes e exportação externa em `.sbackup`. Antes de substituir registros numa restauração, cria-se uma cópia local criptografada; se a cópia falhar, a restauração é interrompida. O histórico não apaga backups automaticamente e não comprova integridade até a abertura com a senha. Mantenha uma cópia externa, pois o histórico local não protege contra perda do disco.
- Os backups anteriores continuam legíveis pela v0.4. A v0.3 não preserva grupos ao salvar, portanto não use versões antigas para editar backups novos. O formato criptográfico permanece v1; a proteção se aplica ao conteúdo do cofre, não a metadados do SQLite, tamanho ou datas dos arquivos.
- Dependência `Microsoft.Data.Sqlite` 10.0.13, fixada no projeto e nos testes. Testes adicionados para criação, leitura, atualização, senha incorreta, duplicatas e ausência de campos em texto puro no banco. Os testes C# ainda não foram executados.

## Novidades v0.5.0
- A janela Atomic Mail permite salvar explicitamente a referência da pasta de uma caixa existente no registro selecionado. O vínculo é criptografado junto com o registro e incluído no backup, mas **não** inclui credenciais, tokens ou mensagens. A identidade da caixa não é verificada. O caminho pode precisar ser corrigido após restauração em outro computador. Não há criação de caixas, captura de códigos nem consultas automáticas.
- Abra Caixas associadas para escolher um registro já vinculado, ou Desvincular caixa para apagar apenas a referência. Cada consulta é manual, limitada a metadados e a uma caixa por vez. A janela de consulta permanece modal (não é uma caixa de entrada embutida na janela principal).
- Configurações locais: bloqueio por inatividade em 1, 3, 5, 10 ou 15 minutos. A preferência fica em settings.json, sem dados sensíveis. Diálogos modais ainda suspendem o bloqueio; a interação WebView2 pode não contar como atividade WPF.
- Diagnóstico de dependências: versão do runtime .NET, inicialização WebView2 e presença de node.exe/npx no caminho padrão. Não confirma versão ou funcionamento do CLI Atomic Mail, nem faz chamadas de rede.
- Log local rotativo de eventos permitidos, sem conteúdo de mensagens, nomes, caminhos, tokens ou textos de exceções. Datas de uso ficam visíveis em texto puro; não é um log de auditoria completo. Não é incluído nos backups.
- Backups anteriores permanecem legíveis; versões anteriores podem descartar vínculos ao regravar. Não use versões antigas para editar dados novos.
- Distribuição: em Windows, execute `powershell -File packaging/Publish-Windows.ps1 -SelfContained` para executar os testes e gerar a pasta portátil x64 (requer SDK .NET 10). WebView2 continua necessário. Para criar um instalador opcional, compile `packaging/SteamAccountManager.iss` com Inno Setup 6 após gerar a pasta portátil. O instalador não inclui WebView2 nem Node.js; o diretório de dados fica separado da instalação. Scripts não executados neste ambiente.
- Validação: verificações estáticas apenas. Nenhum binário ou instalador compilado, nenhum teste C# executado e nenhuma caixa real consultada. A integração GitHub continua sem publicação confirmada.

## Novidades v0.6.0
- Navegação em duas áreas (Contas e Ferramentas), com status compartilhado. A consulta Atomic Mail continua em janela separada, manual e limitada a metadados.
- Alteração de senha mestra com confirmação da senha anterior e nova senha, nova derivação e gravação transacional no SQLite. Uma cópia local é criada antes da alteração. Backups antigos e o arquivo legado não são recriptografados: conserve as senhas antigas em local seguro. A alteração não revoga acesso a cópias antigas.
- Backups automáticos opcionais (desativados por padrão), a cada 1, 6, 12 ou 24 horas, verificados a cada minuto quando o aplicativo está aberto, desbloqueado e sem diálogo modal. A primeira cópia pode ser imediata. A agenda usa a data do último arquivo automático local; não funciona com o aplicativo fechado e não apaga arquivos antigos.
- Exportação JSON somente de apelidos mediante confirmação explícita, em arquivo novo e sem criptografia. O importador de listas JSON existente aceita esse formato.
- Testes adicionais preparados para alteração de senha, falha de autenticação, agenda de backup e persistência da preferência. A compilação e os testes no Windows ainda não foram executados.
- Limitações: não há bloqueio durante diálogo modal, caixa de entrada embutida, auditoria independente, ativação de Steam Guard ou automação de cadastro. Não há publicação confirmada no GitHub.

O bloqueio é reavaliado ao encerrar o último diálogo caso o intervalo já tenha expirado. Isso não impede acesso enquanto um diálogo continua aberto.

## Novidades v0.7.0 — registro individual de caixa Atomic Mail
- A versão 0.6.0 foi compilada com sucesso no GitHub Actions (execução 47024688166). Esta nova versão ainda precisa passar pela compilação.
- Na janela Caixa Atomic Mail, informe um nome escolhido por você, selecione `scheduled` ou `on-demand` e clique em Registrar caixa. Escolha uma pasta nova e vazia, fora do repositório Git, e confirme. O aplicativo usa o CLI previamente instalado/cacheado, sem shell nem instalação automática.
- Ao confirmar o resultado, clique em Salvar vínculo e fechar. O endereço retornado, accountId e referência da pasta são gravados no cofre criptografado. A consulta de metadados continua manual. Não há geração aleatória, registro em lote, tentativas automáticas, extração de códigos ou encadeamento com cadastro Steam.
- `credentials.json`, `session.jwt` e `capability.jwt` são geridos pelo CLI na pasta escolhida. São dados sensíveis; não entram nos backups do cofre. Preserve-os separadamente em armazenamento protegido; o backup de registros sozinho não restaura acesso à caixa. Nunca envie esses arquivos ao GitHub.
- `scheduled` não inicia agendamento por si só; configure o agendamento diário em um host compatível conforme documentação ou consulte manualmente. O aplicativo não agenda o CLI.
- O parser aceita a resposta JSON documentada com inbox e accountId no nível superior. Se o CLI retornar uma forma diferente ou ocorrer timeout, preserve a pasta e confira o resultado manualmente antes de tentar novamente. Nenhum registro real foi criado durante a autoria.
- Testes de validação do nome, parser, rejeição de identidade divergente e persistência criptografada do identificador adicionados, ainda não executados.
