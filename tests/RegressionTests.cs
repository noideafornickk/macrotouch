using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static int _passed;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        // Arguments, when given, run only the groups whose name contains one
        // of them (the mutation runs use this to exercise one group at a time).
        private static string[] _only = new string[0];

        [STAThread]
        private static int Main(string[] args)
        {
            // The app turns the visual styles on first thing (Program.cs); the runs
            // leave them off, as they always have. Pictures for the person are
            // taken as the app paints (a menu's selection in the theme's colour)
            // with MT_ESTILOS=1.
            if (Environment.GetEnvironmentVariable("MT_ESTILOS") == "1")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            _only = args ?? new string[0];
            // Each state at once: the groups look at what a click leaves, not at
            // a slide on its way (TestMotion turns it back on for itself).
            Motion.Enabled = false;
            // Opening a window of the app cleans old recordings off its thread:
            // never in the middle of another group's recordings (one group turns it on).
            MainForm.CleanRecordingsAtStart = false;
            // 3.5.1: a recording or a rehearsal waits in the game for the record
            // key; the groups that follow one from its start go on at once, as
            // before (the groups of the key turn the wait on for themselves).
            MainForm.StartAtOnceForTests = true;
            // A child run of this same program with groups that break the
            // guard's rules on purpose (see TestGuardFailsTheRun).
            bool guardSelfCheck = _only.Length > 0 && _only[0] == GuardSelfCheckFlag;
            if (guardSelfCheck) { var rest = new string[_only.Length - 1]; Array.Copy(_only, 1, rest, 0, rest.Length); _only = rest; }
            StartGuard();
            // The windows of a run open without taking the foreground from
            // whatever the person has in front (a game with a macro running on
            // it, say), and the app's questions stay off the screen.
            ChromeForm.QuietForTests = true;
            // 3.4: no group ever hooks the real keyboard or reads the keys the
            // person has down (a game being played): the recorder's keys come
            // from the groups themselves.
            Recorder.KeyIsDownForTests = delegate { return false; };
            Recorder.KeyHookForTests = new object();
            IntPtr previousForeground = Native.GetForegroundWindow();
            try
            {
                return guardSelfCheck ? RunGuardViolations() : RunAll();
            }
            finally
            {
                // Only what this run took goes back. When the person switched
                // windows during the run (to the game), handing the foreground
                // to the window of the start took it from the game.
                if (previousForeground != IntPtr.Zero && Native.IsWindow(previousForeground) && ForegroundIsOurs())
                    SetForegroundWindow(previousForeground);
            }
        }

        // A plain window of a test (a game, a host, another program's
        // stand-in): shown, it never takes the foreground.
        internal class QuietForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private static bool ForegroundIsOurs()
        {
            var front = Native.GetForegroundWindow();
            if (front == IntPtr.Zero) return false;
            using (var me = Process.GetCurrentProcess()) return Native.ProcessIdOfWindow(front) == (uint)me.Id;
        }

        private static int RunAll()
        {
            try
            {
                RunVisualReferenceTests();
                RegisterVisualReferenceUiTests();
                RegisterVisualReferenceIntegrationTests();
                RegisterReferenceComparisonLayoutTests();
                RegisterVisualReferenceDesktopTests();
                RegisterGuideIntegration3523Tests();
                RegisterRecorderTail3523Tests();
                RegisterInitialReference3523Tests();
                RegisterCombinedViewer3523Tests();
                RegisterInitialReferenceDesktop3523Tests();
                RegisterJitterDefaults3524Tests();
                RegisterSlotRename3524Tests();
                RegisterControlRename3524Tests();
                RegisterReferenceSetting3525Tests();
                RegisterManualGuide3525Tests();
                RegisterPreparationIntegration3525Tests();
                RegisterEditorGuideSave3525Tests();
                RegisterCompactPreparation3526Tests();
                RegisterMacroFrameRecording3526Tests();
                RegisterMacroPhotoPicker3526Tests();
                RegisterRecordingFramesIntegration3526Tests();
                Run("enquadramento: geometria com reservas, alvos e sem entrada", ReferenceProjectionTests.RunChecks);
                Run("camera beta: envelope recusa leitor antigo e perfil invalido", CameraEnvelopeTests.RunChecks);
                Run("repositorio: fixtures opcionais e release isolada", RepositoryPortabilityTests.RunChecks);
                Run("camera beta: parser de sete regioes e solver puro", CameraVisionControllerTests.RunSyntheticChecks);
                RunCameraFixture("camera beta: sete regioes, reservas, JPEG e piso ensinado", CameraVisionControllerTests.RunHelperFixtureChecks);
                Run("camera beta: UI em duas etapas e salvamento", CameraUiPolicyTests.RunChecks);
                Run("camera beta: emergencia apos captura", TestCameraHotkeysAfterCapture);
                Run("camera beta: modo e segunda vaga bloqueados durante ajuste", TestCameraBusyUiGuards);
                Run("importação e limites de macro", TestMacroSanitization);
                Run("save atômico e recuperação", TestMacroSaveAndRecovery);
                Run("nomes longos nunca sobrescrevem", TestUniqueLongNames);
                Run("settings portáteis", TestPortableSettings);
                Run("confinamento da biblioteca", TestLibraryConfinement);
                Run("relógio monotônico e falha de captura", TestFreezeWatch);
                Run("âncoras não se autodesativam", TestAnchorsStayTrusted);
                Run("transformação de endpoints e trajetos", TestCoordinateTransform);
                Run("coordenadas client persistem com fallback seguro", TestClientCoordinatePersistence);
                Run("compatibilidade de autoclique salvo", TestAutoClickCompatibility);
                Run("seletor unificado preserva os três modos", TestUnifiedModeSelection);
                Run("layout mantém modos e ações no cabeçalho", TestUnifiedModeLayout);
                Run("geometria segura da janela", TestWindowGeometry);
                Run("interferência física não redireciona clique", TestApprovedCursorPoint);
                Run("parada imediata durante hold", TestPlayerCancellation);
                Run("reinício imediato após Finished", TestImmediateRestart);
                Run("perda de foco durante hold", TestHealthDuringAction);
                Run("cancelamento do teste do editor", TestStepCancellation);
                Run("timing release-até-down do gravador", TestRecorderTiming);
                Run("cancelamento ADB antes do envio", TestAdbCancellationBarrier);
                Run("identidade do jogo pelo nome do processo", TestGameIdentityByProcessName);
                Run("âncoras seguem a janela mapeada", TestAnchorsFollowMappedWindow);
                Run("botão nunca corta o texto", TestIconButtonNeverCutsCaption);
                Run("motivo curto com detalhe e pergunta ao descartar", TestShortReasonAndDiscardPrompt);
                Run("autoclique antigo perde o limite de tempo com aviso", TestAutoClickTimeLimitRemoved);
                Run("memória por modo nas vagas", TestModeMemory);
                Run("pílula mede o limite sem depender da janela visível", TestCompactLimitWithoutShownWindow);
                Run("janela principal descartada desliga os próprios timers", TestDisposedMainFormStopsTimers);
                Run("janela principal descartada para os players e solta o gravador e o ADB", TestDisposedMainFormReleasesRuns);
                Run("erro num evento da interface reprova o grupo, sem caixa do Windows", TestGuardKeepsUiExceptions);
                Run("páginas do trilho mostram só a escolhida", TestSettingsTabsSwitch);
                Run("ADB reconhece o BlueStacks pelos dois nomes", TestAdbSerialIdentity);
                Run("biblioteca aceita OneDrive e recusa atalhos", TestLibraryReparseRules);
                Run("tecla da 2ª vaga só conta com 2ª vaga", TestSettingsSecondKeyRule);
                Run("variação aleatória não empurra o clique para fora", TestJitterStaysInside);
                Run("autoclique pula o clique fora do jogo e continua", TestAutoClickSkipsBlockedClick);
                Run("deslocamento que falha não encerra o macro", TestTravelFailureIsNotFatal);
                Run("gravação do PC nunca é descartada", TestDesktopTakeIsKept);
                Run("outra vaga continua configurável com uma rodando", TestOtherSlotEditableWhileRunning);
                Run("teclas aparecem nos botões ao abrir", TestKeyHintsAtStartup);
                Run("com duas vagas, o cartão e o editor dizem de qual macro são", TestTwoSlotsNameTheirMacro);
                Run("janela noutra forma: o app planeja a forma gravada", TestWindowFitPlan);
                Run("janela maximizada de verdade volta à forma gravada", TestWindowFitOnRealWindow);
                Run("recusa do Rodar aparece na vaga e na pílula", TestRefusalReachesTheStrip);
                Run("macro antigo de posições fixas é anunciado", TestFixedPositionsAreAnnounced);
                Run("layout sem cortes nem sobreposição", TestLayoutHasNoCuts);
                Run("avisos cabem inteiros onde aparecem", TestMessagesFit);
                Run("passo que para o macro vem numerado", TestStopNamesTheStep);
                Run("autoclique sem vínculo diz que o mouse saiu", TestUnboundPauseReason);
                Run("janela do jogo fechou: para, não adota outra", TestBoundRunStopsWhenWindowCloses);
                Run("ponto fora da tela não vira clique na borda", TestOffScreenTravelIsNotAPressPoint);
                Run("janela encolhida mostra o motivo exato da pausa", TestStripShowsPauseCause);
                Run("editor sem o jogo: motivo certo e passo novo dentro do jogo", TestEditorOffline);
                Run("título do problema do ADB acompanha o erro atual", TestAdbProblemFollowsError);
                Run("chip do emulador não fica preso em Procurando o BlueStacks", TestEmuCheckNeverSticks);
                Run("chip do emulador guarda a última resposta", TestEmuChipKeepsLastAnswer);
                Run("porta do BlueStacks precisa ser dele", TestAdbPortOwner);
                Run("adb connect só quando pode ajudar", TestAdbConnectOnlyWhenUseful);
                Run("tecla de digitação como atalho global pede confirmação", TestTypingKeyNeedsConsent);
                Run("título da pausa acompanha a causa", TestPauseFollowsReason);
                Run("opção de ADB lida do bluestacks.conf", TestAdbOptionParsing);
                Run("clique na própria janela não conta como outro programa", TestRecorderIgnoresOwnWindows);
                Run("configurações ilegíveis dizem que foram reiniciadas", TestSettingsResetIsReported);
                Run("só macro do emulador rodando ocupa o ADB", TestEmulatorBusyRule);
                Run("gravação: janela, área, escala e tipo do passo", TestKeepOnWindowRules);
                Run("editor: passo novo dentro do jogo e Salvar aponta o passo fora", TestEditorNewStepAndSaveCheck);
                Run("emulador: passo fora da tela recusa o Rodar", TestEmulatorStepOutsideScreen);
                Run("nada pinta direto na tela quando é descoberto", TestNothingPaintsOnErase);
                Run("habilitar um controle não repinta a janela no meio da mudança", TestEnabledChangeWaitsForPaint);
                Run("troca de página entra na tela de uma vez", TestFaderCoversBeforeSwitch);
                Run("clique no meio do fade continua da mistura na tela", TestFaderRestartsFromBlend);
                Run("relayout da janela principal entra na tela de uma vez", TestLayoutPresentedAtOnce);
                Run("Mostrar e Editar na tela dizem por que não abrem", TestOnScreenRefusalIsVisible);
                Run("janela principal sai da frente durante Editar na tela", TestMainWindowStepsAside);
                Run("paleta do Editar na tela: texto inteiro e Adicionar clique", TestVisualPaletteFitsAndAdds);
                Run("Mostrar liga e desliga, e cada passo clicado aparece ou some", TestShowSwitchPicksSteps);
                Run("mapa com cor principal magenta continua visível", TestOverlayMagentaAccent);
                Run("clicar num marcador sem arrastar não gasta um Desfazer", TestClickWithoutDragKeepsUndo);
                Run("Mostrar e Editar na tela acham o jogo que voltou depois de abrir os Passos", TestEditorFindsGameOnClick);
                Run("outra cópia aberta: diz a versão e a pasta e fecha se pedir", TestOtherCopyIsNamedAndClosed);
                Run("outra cópia: só o que é MacroTouch, e nunca o processo que ficou com o id dela", TestOtherCopyIdentity);
                Run("a versão aparece na barra de tarefas e na Ajuda", TestVersionIsVisible);
                Run("trilho abre só com o mouse parado e nunca com o mouse ocupado", TestRailHoverRules);
                Run("trilho fixado cresce para a esquerda sem mexer no miolo", TestPinnedRailKeepsCore);
                Run("páginas só com nada rodando, e soltam as teclas", TestPagesBlockAndReleaseKeys);
                Run("gaveta abre pela linha ⚙, lembra a aba e some nas páginas", TestDrawerRules);
                Run("Teclas vale na hora e recusa no campo", TestKeysPageLive);
                Run("Se travar: o Vigia nunca fica sem detector", TestGuardPageRules);
                Run("Janela: trilho e transparência valem na hora", TestWindowPageLive);
                Run("Biblioteca: renomear, Lixeira e Usar chegam à vaga", TestLibraryPageFollowsSlots);
                Run("Tirar a proteção na gaveta muda o cartão na hora", TestUnbindFromDrawerRefreshes);
                Run("Aparência: o conteúdo ocupa os cartões", TestLookPageFillsCards);
                Run("o cartão diz cada coisa uma vez", TestCardSaysEachThingOnce);
                Run("Como rodar no formato do mock: ícone, nome e controle na mesma linha", TestRunLinesLikeTheMock);
                Run("o que abre e fecha desliza e para no lugar", TestMotion);
                Run("Tirar a proteção salva antes o que só está na vaga", TestUnbindSavesPendingChange);
                Run("Exportar da gaveta: nada rodando, vaga salva, teclas soltas no diálogo", TestDrawerExportRules);
                Run("Duplicar: nada rodando, e o cartão mostra a cópia que entrou", TestSaveCopyRules);
                Run("Gravar da vaga escolhida não fica cinza pela outra", TestRecordTileWithOtherSlot);
                Run("gravar numa vaga vazia liga as ações da automação", TestTakeIntoEmptySlotRefreshes);
                Run("só a Biblioteca espera a vaga ser salva", TestOnlyLibraryWaitsForSave);
                Run("trilho fixado na borda: reabre no mesmo lugar", TestPinnedNearEdgeReopensInPlace);
                Run("layout a 125% (DPI simulado)", TestLayoutAt125);
                Run("a roda rola a página, não muda valores", TestWheelScrollsThePage);
                Run("tecla segurada não responde pergunta", TestHeldKeyDoesNotAnswer);
                Run("Teclas: conflito antigo não trava outra tecla", TestKeysOldClashDoesNotBlock);
                Run("Se travar: tecla herdada que não chega ao jogo vira Escape", TestGuardChecksInheritedKey);
                Run("stepper mantém o visual da edição depois do tema", TestStepperEditKeepsLook);
                Run("campo com foco entra na vista da página", TestFocusComesIntoView);
                Run("ícone grande do jogo: 256 px, transparente, esmaecido e achado depois de atualizar", TestBigIcon);
                Run("janelas de teste não tomam a frente", TestTestWindowsDoNotActivate);
                Run("Lixeira mostra tudo, sem o filtro escondido", TestTrashShowsEverything);
                Run("paleta do Editar na tela diz por que não salvou e o que desfez", TestPaletteSaysWhy);
                Run("lista Trocar nunca troca o item de uma vaga ocupada", TestPickerNeverFillsBusySlot);
                Run("settings.json preso não vira padrão gravado por cima", TestSettingsSurviveAHeldFile);
                Run("trava de uma cópia só: administrador e clique duplo", TestSingleInstanceLock);
                Run("campo de texto: apagar com o mouse segurado não derruba", TestTextFieldShrinksSafely);
                Run("atalhos do Windows pedem confirmação, e o Vigia nunca manda tecla do app", TestShortcutKeysAreWarned);
                Run("Segurar curto: o campo mostra o que o passo guarda", TestHoldShowsItsRealLength);
                Run("Segurar dura o tempo pedido", TestHoldLastsWhatWasAsked);
                Run("tamanho da tela do emulador em todo Android (7 a 14)", TestEmulatorSizeEveryAndroid);
                Run("página aberta: as teclas voltam fora do app e agem no Controle", TestKeysComeBackOutsideTheApp);
                Run("editor, perguntas e barra de título acompanham a escala do Windows (125% simulado)", TestDialogsScaleWithTheScreen);
                Run("sem trabalho à toa: timer da pílula, pulsos e fade seguem o Windows", TestNoWorkWithoutAReason);
                Run("nome reservado do Windows com ponto (con.2)", TestReservedNamesWithADot);
                Run("textos dizem o que acontece (passo novo, importação, Ajuda, Lixeira, Teclas)", TestTextsSayWhatHappens);
                Run("teclado, parte simples: pergunta no botão seguro, menus, anéis e Esc no número", TestKeyboardBasics);
                Run("emulador diz o que está errado (assinatura, porta 5037, bluestacks.conf, UTF-8)", TestEmulatorSaysWhatIsWrong);
                Run("sobras: vigia da lista, cliques rápidos em ↑/↓, cache da imagem, \"Parando tudo\"", TestSmallLeftovers);
                Run("gaveta da 3ª rodada: Como rodar refeito na troca, Detalhes sem rolar, nota como dica", TestThirdRoundDrawer);
                Run("aberto de dentro do zip: avisa e não começa", TestRefusesToRunFromTheZip);
                Run("arquivos da 2.9 servem como estão na 3.0.1 (settings.json e macros)", TestFilesFrom29Work);
                Run("Vigia: tecla do app, Escape tomado, aviso ao abrir e a tecla da 2ª vaga só com duas vagas", TestVigiaKeyEdges);
                Run("tecla segurada age uma vez só; Stepper e Slider mostram o foco depois do clique", TestHeldKeysActOnce);
                Run("configurações não lidas: fechar não pergunta; falha real ainda pergunta", TestUnreadSettingsCloseQuietly);
                Run("restaurado da Lixeira aparece mesmo com filtro", TestRestoredIsShown);
                Run("passo novo sem o jogo aberto cai junto dos passos e diz isso", TestNewStepAmongSteps);
                Run("ADB: porta ocupada só com as palavras do ADB; erro lido em UTF-8 até o chip", TestAdbServerProblems);
                Run("animações do Windows relidas quando a configuração muda", TestMotionFollowsWindows);
                Run("paradas do Vigia dizem por que não tentaram a tecla do app", TestVigiaStopsSayWhy);
                Run("emulador: Rodar e Gravar não travam a janela esperando o BlueStacks", TestEmulatorNeverFreezesTheWindow);
                Run("emulador: os Passos nunca esperam o ADB", TestEditorNeverWaitsForAdb);
                Run("emulador: procurar o ADB fora da janela", TestAdbSearchOffTheWindow);
                Run("Vigia sem imagem: segunda opinião, aviso e pontos que não somem no preto", TestVigiaWithoutAPicture);
                Run("arquivo preso por um instante: salvar, renomear, Lixeira e restaurar tentam de novo", TestHeldFilesAreTriedAgain);
                Run("menores: monitor ligado ao lado, chip do jogo, relógio da rodada, desligamento do Windows", TestSmallerOnesOfTheWindow);
                Run("teclado: o trilho", TestRailByKeyboard);
                Run("teclado: a lista Trocar", TestPickerByKeyboard);
                Run("teclado: as linhas das vagas", TestSlotRowsByKeyboard);
                Run("teclado: o foco acompanha a página", TestFocusFollowsThePage);
                Run("teclado: nada some com o teclado dentro", TestNothingHidesTheKeyboard);
                Run("revisão 3.1: BlueStacks mira, fixa a rodada e conecta", TestAimPinAndConnect);
                Run("revisão 3.1: o mapa dos Passos usa a janela do tamanho lido", TestEditorMapsTheSizesInstance);
                Run("revisão 3.1: importar na raiz da unidade, macro regravado, nome longo", TestImporterRootsTwinsAndLongNames);
                Run("revisão 3.1: desligamento, chip, espera do BlueStacks, aviso e nota", TestMainWindowReviewFixes);
                Run("revisão 3.1: Vigia na área do jogo, jogo travado, foto preta, pontos pretos", TestVigiaReviewFixes);
                Run("revisão 3.1: arrasto sem botão, nova tentativa e versão do Windows", TestDragsRetriesAndVersion);
                Run("revisão 3.1: a escala do texto segue a janela em uso", TestTextScaleFollowsTheWindowInUse);
                Run("teclado: setas no Editar na tela", TestMapArrows);
                Run("teclado: a tecla de gravar escolhe a janela do autoclique", TestPickWindowByKey);
                Run("importar: copia sem mover nem mudar a cópia antiga", TestImporterCopiesNeverMoves);
                Run("importar: onde procurar as cópias antigas", TestImporterFindsOlderCopies);
                Run("importar: primeira abertura e configurações na próxima abertura", TestFirstOpenAndPendingSettings);
                Run("importar: Ajuda > Trazer de outra versão", TestHelpBringsFromOtherVersion);
                Run("bluestacks: várias instâncias, janela e dispositivo da mesma", TestManyBlueStacksPairing);
                Run("bluestacks: toque lento do Android não é pulado", TestSlowInputIsNotDropped);
                Run("bluestacks: a rodada diz e mantém a sua instância", TestRunSaysItsInstance);
                Run("escala: o texto do app acompanha a escala da janela", TestTextFollowsTheWindowScale);
                Run("windows 11: borda e cantos do DWM, pílula e menus", TestWindows11Frame);
                Run("escala: marcadores do mapa na escala da tela", TestMapMarkersFollowTheScreen);
                Run("menores: barra da Biblioteca arrasta e pagina", TestLibraryScrollBarDrags);
                Run("menores: a pílula nunca tira a frente do jogo", TestPillNeverTakesTheFront);
                Run("3.2: achar um botão na imagem do jogo (lugar, escala, cor, área, nada liso)", TestImageFinder);
                Run("3.2: o passo procura o botão e clica onde ele está agora", TestStepFindsItsButton);
                Run("3.2: botão não achado: clicar onde foi gravado, parar, ou pular sem clicar às cegas", TestStepFindWhenMissing);
                Run("3.2: a busca do passo no arquivo: valores corrigidos, arrasto sem busca, cópias separadas", TestStepFindSanitized);
                Run("3.2: fluxo: continua de onde parou, do começo, para o fluxo", TestFlowReactionsAndReturn);
                Run("3.2: fluxo: a reação de cima interrompe a de baixo e a de baixo espera", TestFlowHigherInterruptsLower);
                Run("3.2: fluxo: a reação espera a imagem sumir (ou 10 s) antes de agir de novo", TestFlowWaitsForThePictureToGo);
                Run("3.2: ensaio: pergunta só na primeira vez; \"não é isso\" desliga a reação", TestFlowRehearsalAsksFirst);
                Run("3.2: ensaio \"Eu jogo\": só olha, nunca clica nem para", TestFlowWatchOnlyNeverActs);
                Run("3.2: fluxo pausa e retoma quando pedido", TestFlowPausesOnRequest);
                Run("3.2: o arquivo do fluxo: ida e volta, nomes presos à biblioteca, conferida só enquanto igual", TestFlowFileAndRules);
                Run("3.3: página Fluxos: nunca rola, seletor no alto, principal no meio do mapa, zoom pela roda, o cartão no painel; tudo salvo na hora", TestFlowsPage);
                Run("3.3: mapa do fluxo: afastar abaixo de 60% não aproxima, as linhas acabam dentro do mapa, texto na escala da janela", TestFlowMapView);
                Run("3.2: janela da reação: captura com cliques, recorte de volta, Testar agora, texto inteiro", TestReactionWindow);
                Run("3.2: captura no jogo: imagem congelada ou tirada na hora, recorte de volta na escala, clique exigido", TestCaptureSessions);
                Run("3.2: captura nunca prende: a barra fica por cima da imagem congelada; Esc, Alt+F4 e a tecla de gravar de novo encerram", TestCaptureNeverTraps);
                Run("3.2: faixa e resultado do ensaio sem cortes; Ajustar diz qual reação", TestRehearsalWindowsLayout);
                Run("3.2: ensaio inteiro: pergunta, conferida, não é isso, deixou passar, marcas e resultado", TestRehearsalEndToEnd);
                Run("3.2: ensaio começa pela página (quem joga) e pelo Rodar da vaga", TestRehearsalStartsFromPage);
                Run("3.2: ensaio pedido e cancelado não vira ensaio depois", TestPendingRehearsalLetGo);
                Run("3.2: com a outra vaga rodando, a tecla de gravar para tudo e o resultado não deixa a página armada", TestRehearsalKeyWithOtherSlot);
                Run("3.2: importar fluxo renomeia os macros de uma vez (sem cadeia)", TestImportRenamesAtOnce);
                Run("3.2: continua de onde parou: a pausa interrompida é cumprida depois", TestFlowContinueKeepsThePause);
                Run("3.2: macro usado por fluxo: Passos e Regravar perguntam (nos dois ou cópia)", TestSharedMacroSave);
                Run("3.2: Trocar lista os fluxos; Biblioteca renomeia e avisa sabendo dos fluxos", TestTrocarAndLibraryKnowFlows);
                Run("3.2: Trazer de outra versão traz os fluxos com os macros como vieram", TestBringFlowsFromOtherCopy);
                Run("3.2: faixa, contornos e janela do app fora da imagem que o fluxo compara (tela real)", TestRehearsalLeftOutOfPictures);
                Run("3.2: Testar agora olha o jogo sem as janelas do app por cima (tela real)", TestTestNowLeavesAppWindowsOut);
                Run("3.3: gravação: 1 foto por segundo, tela igual não é salva de novo, fotos em JPEG 90 e índice", TestRecordingPhotos);
                Run("3.3: gravação: momentos só onde a tela mudou de repente", TestRecordingMoments);
                Run("3.3: gravação: limites param sozinhos e dizem por quê (20 minutos, disco, tamanho, erro, disco lento)", TestRecordingLimits);
                Run("3.3: gravação: app fechado no meio deixa o que foi gravado; cancelar e vazia não deixam nada", TestRecordingSurvivesClose);
                Run("3.3: gravações: apagar só os arquivos delas, limpeza por idade (7, 30, nunca), nunca por junção", TestRecordingCleanup);
                Run("3.3: fluxo guarda só o nome da gravação; exportar e importar não levam; índice conferido", TestRecordingLinkAndIndex);
                Run("3.3: gravar uma rodada: pergunta quem joga, só a faixa fica (fora dos cliques), fotos só com o jogo na frente, Parar guarda no fluxo e troca a anterior; limite, disco e app fechado", TestRecordRound);
                Run("3.3: gravação pedida e cancelada não vira gravação depois; ensaio e gravação pedidos não se misturam", TestPendingTakeLetGo);
                Run("3.3: o Windows desiste de desligar: o app volta a aparecer, nunca fica sem janela", TestShutdownGivenUp);
                Run("3.3: recorte e cliques na foto: arrastar, mover, marcar, arrastar ponto, desfazer, dentro do recorte", TestPictureMarks);
                Run("3.3: busca na gravação: em quais segundos aparece, quando agiria (rearme), quase, juntas, cancelar", TestRecordingSearch);
                Run("3.3: janela da gravação: momentos, teclas, recorte com veredito nas fotos, clique numa foto seguinte, salvar; teste das reações; escolher de novo; 12 reações; sem gravação", TestRecordingViewer);
                Run("3.3: Configurações › Ao rodar: gravações dos fluxos (7, 30, nunca), o que está guardado, abrir a pasta, apagar todas", TestRecordingSettingsCard);
                Run("3.3: abrir o app apaga as gravações sem uso (Nunca não apaga)", TestRecordingsCleanedAtStart);
                Run("3.3: Trazer de outra versão traz a gravação de cada fluxo (só os arquivos dela, nunca por junção)", TestBringRecordingsFromOtherCopy);
                Run("3.3.1: mapa com grade: acompanha o zoom e a vista, cartões iguais e separados, miniatura na forma da tela", TestFlowMapGrid);
                Run("3.3.1: folha de gravar e de ensaiar: fatos, contagem, troca, teclado, sem cortes", TestRoundSheet);
                Run("3.3.1: gravar pela página Fluxos: sem Controle nem tira, de volta à página e aos prints, vaga devolvida, recusa na página, contagem", TestRecordFromPage);
                Run("3.3.1: gravação que parou sozinha: diz por quê e em que passo; a de antes fica até a escolha", TestTakeStoppedByItself);
                Run("3.3.1: janela da gravação: Gravar outra rodada, e as teclas avisam com ela aberta", TestViewerKeysAndAgain);
                Run("3.3.1: gravação pedida no emulador: a página espera o BlueStacks; recusada, as teclas voltam à página", TestPageWaitsForEmulator);
                Run("3.3.1: vaga emprestada: o settings.json guarda o que ela tinha; vazia, volta com a sua velocidade", TestLoanSavedAsBefore);
                Run("3.3.1: resultado do ensaio age na vaga ensaiada, mesmo com a outra escolhida", TestRehearsalResultOnItsSlot);
                Run("3.3.1: fechar no meio da gravação e desistir: a vaga só volta quando o fluxo termina", TestCloseGivenUpKeepsLoan);
                Run("3.3.1: faixa da gravação e aviso de que parou sozinha, sem cortes a 100%, 125% e 150%", TestTakeBarAndBannerLayout);
                Run("3.3.1: janela comum (como no app) volta aos prints depois da gravação", TestPrintsBackOnPlainWindow);
                Run("3.3.3: captura em dois passos: recorte sozinho (clique solto não marca), Próximo só com recorte que serve, cliques sem mexer no recorte", TestCaptureTwoSteps);
                Run("3.3.3: capturas: ao vivo de novo (imagem de agora, recorte de antes, Congelar de novo), só os cliques, sem clique, botão de um passo", TestCaptureVariants);
                Run("3.3.3: janela da reação: as duas maneiras, a foto de onde veio, capturar no jogo esquece a gravação, escolher na gravação volta sem gravar", TestReactionFormSourceAndPick);
                Run("3.3.3: caixa de pergunta nova: pergunta no título, nome à parte, negrito sem marcas, ícone certo; Biblioteca com Cancelar primeiro", TestQuestionBox333);
                Run("3.3.3: Desfazer tira os cliques de antes; a barra alarga com tecla longa e não sai da tela", TestCaptureUndoAndFit);
                Run("3.3.3: sem cortes a 100%, 125% e 150%: barra de captura, janela da reação, Procurar este botão (e seu Tab), pergunta", TestLayout333);
                RunFlowRuntimeFixTests();
                RunFlowStorageFixTests();
                RunFlowVisualFixTests();
                RunFlowMigrationFixTests();
                RunImport335Tests();
                RunKeys34Tests();
                RunPower341Tests();
                RunClosure341Tests();
                RunRoundTakeLifecycle341Tests();
                RunEditor341Tests();
                RunRecorder341Tests();
                RunKeysRuntime341Tests();
                RunFixes342Tests();
                RunJanela343Tests();
                RunJanela344Tests();
                RunKit345Tests();
                RunBranches35Tests();
                RunBranches35UiTests();
                RunFlowMacros35Tests();
                RunRehearsal35Tests();
                RunFixes351Tests();
                RunFixes352Tests();
                RunFixes353Tests();
                RunFixes354Tests();
                RunFixes355Tests();
                RunFixes356Tests();
                RunFixes358Tests();
                RunFixes359Tests();
                RunFlowsVisual3511Tests();
                RunFlowPreviewTests();
                RunFlowEditHistoryTests();
                RunFlowDiagnosticTests();
                RegisterFlowTools3512Tests();
                RegisterFlowDiagnosticUi3512Tests();
                RunFlowLiveDiagnostics3512Tests();
                RegisterBranding3513Tests();
                RegisterDialogPolicy3513Tests();
                RegisterFlowGuidedPreview3513Tests();
                RegisterFlowGuidedUi3513Tests();
                RegisterFlowPreviewReturn3513Tests();
                RegisterFlowDiagnostic3513Tests();
                RegisterFlowSelection3514Tests();
                RegisterTrashIcons3514Tests();
                RegisterReactionControls3514Tests();
                RegisterFixes3515Tests();
                RegisterFixes3516Tests();
                RegisterControls3517Tests();
                RegisterControls3518Tests();
                RegisterTrocar3519Tests();
                RegisterKeys3520Tests();
                RegisterValidation3521Tests();
                RegisterOverlay3521Tests();
                RegisterInput3521Tests();
                RegisterLayout3521Tests();
                RegisterFlowLibraryGroupsTests();
                RegisterLibrary36Tests();
                RegisterRedesign36Tests();
                RegisterFlowInspector3511Tests();
                RunFlowSession3511Tests();
                RegisterFlowMotorReviewTests();
                RunStorageReviewTests();
                RunFlowMapLayoutTests();
                RunDetailCopy3510Tests();
                RegisterFlowWorkspaceTests();
                RunFixes357UiTests();
                RunKeyboard357Tests();
                RunFlowGuard357Tests();
                Run("fotos: telas para o estudo (só com MT_FOTOS)", TestPhotosForStudy);
                Run("a proteção dos testes faz a rodada terminar com erro", TestGuardFailsTheRun);
                return Summary();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FALHOU: " + ex.Message);
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        // With MT_TESTE_LISTAR=1 a group the guard caught is listed and the
        // run goes on; it still ends with an error, never as passed.
        private static int Summary()
        {
            if (_failed > 0)
            {
                Console.Error.WriteLine("FALHOU: " + _failed + " grupo(s); " + _passed + " passaram");
                return 1;
            }
            if (_warned > 0)
            {
                Console.Error.WriteLine("FALHOU: " + _warned + " grupo(s) com aviso da proteção; " + _passed + " passaram");
                return 1;
            }
            if (_passed == 0 && _skipped > 0)
            {
                Report("IGNORADO: nenhum grupo executado; " + _skipped + " grupo(s) opcionais sem fixtures (nao verificados)");
                return 0;
            }
            Report("PASSOU: " + _passed + "/" + _passed + " grupos executados; " + _skipped + " grupo(s) opcionais ignorados");
            return 0;
        }

        private static int _warned;
        private static int _skipped;

        private static bool MatchesFilter(string name)
        {
            return _only.Length == 0 || Array.FindIndex(_only, delegate(string o) { return name.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0; }) >= 0;
        }

        private static void RunCameraFixture(string name, Action test)
        {
            if (!MatchesFilter(name)) return;
            if (!CameraFixtureOptions.Enabled)
            {
                _skipped++;
                Report("  SKIP  " + name + ": fotos privadas/helper externo; use -IncludeCameraFixtures -CameraFixturesRoot <raiz externa>");
                return;
            }
            // Enabling the group never hides missing fixtures: normal failures
            // and the test guard still pass through Run, exactly as before.
            Run(name, delegate { CameraFixtureOptions.RequireRoot(); test(); });
        }

        private static void Run(string name, Action test)
        {
            if (!MatchesFilter(name))
                return;
            lock (_stray) _stray.Clear();
            // A group that built a main window at a simulated scale leaves its
            // text scale behind (a static): each group starts at the machine's.
            Draw.TextScale = 1f;
            try { test(); }
            catch (Exception ex)
            {
                string during = StrayReport();
                // A test that reaches the app by reflection gets the app's
                // exception wrapped: the report names the one inside.
                var inner = ex;
                while (inner is TargetInvocationException && inner.InnerException != null) inner = inner.InnerException;
                string what = inner == ex ? ex.Message : Describe(inner);
                // MT_TESTE_CONTINUAR=1 (mutation runs, which count every group
                // a mutation breaks) notes the failure and goes on.
                if (Environment.GetEnvironmentVariable("MT_TESTE_CONTINUAR") == "1")
                {
                    Report("  FALHOU  " + name + ": " + what + (during == null ? "" : " | durante o teste: " + during));
                    _failed++;
                    return;
                }
                if (during == null && inner == ex) throw;
                throw new Exception(what + (during == null ? "" : " | durante o teste: " + during), ex);
            }
            string stray = StrayReport();
            if (stray != null)
            {
                // MT_TESTE_LISTAR=1 lists them all in one run instead of stopping;
                // MT_TESTE_CONTINUAR=1 fails the group and goes on, as for a
                // thrown failure (a mutation that leaves a window behind fails
                // its group, not the whole run).
                if (Environment.GetEnvironmentVariable("MT_TESTE_LISTAR") == "1")
                {
                    Console.WriteLine("  AVISO  " + name + ": " + stray);
                    _warned++;
                    return;
                }
                if (Environment.GetEnvironmentVariable("MT_TESTE_CONTINUAR") == "1")
                {
                    Report("  FALHOU  " + name + ": " + stray);
                    _failed++;
                    return;
                }
                throw new Exception(name + ": " + stray);
            }
            _passed++;
            Report("  OK  " + name);
        }

        // The console, and MT_TESTE_RESULTADOS (a file, in UTF-8 whatever
        // the console's code page) when set.
        private static void Report(string line)
        {
            Console.WriteLine(line);
            var file = Environment.GetEnvironmentVariable("MT_TESTE_RESULTADOS");
            if (!string.IsNullOrEmpty(file)) File.AppendAllText(file, line + "\n", new System.Text.UTF8Encoding(false));
        }

        private static int _failed;

        // Nothing a test leaves behind may wait for the person at the
        // machine. An exception in a WinForms event (a timer of a form
        // already disposed, say) is kept here instead of Windows' error box,
        // which came back on every tick; a box nobody answers (a question, a
        // rehearsal's result) is closed after a few seconds, any other window
        // left waiting after a longer while; a test window that stays visible
        // on the screen is noted. Any of them fails the group it happened in.
        private static readonly List<string> _stray = new List<string>();
        private static readonly Dictionary<Form, DateTime> _onScreenSince = new Dictionary<Form, DateTime>();
        private static readonly HashSet<Form> _reported = new HashSet<Form>();
        private static readonly Dictionary<Form, DateTime> _waitingSince = new Dictionary<Form, DateTime>();
        private static System.Windows.Forms.Timer _guard;
        internal const int UnansweredBoxMs = 5000, VisibleWindowMs = 300;
        // Any other window shown to wait for the person (a reaction, a step's
        // search, a capture, the steps editor): its test drives it for a few
        // seconds, never this long. The guard's own check shortens it.
        private static readonly int UnansweredWindowMs = PositiveEnv("MT_TESTE_JANELA_MS", 90000);

        private static int PositiveEnv(string name, int fallback)
        {
            int v;
            return int.TryParse(Environment.GetEnvironmentVariable(name), out v) && v > 0 ? v : fallback;
        }

        private static void StartGuard()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                lock (_stray) _stray.Add("exceção num evento da interface: " + Describe(e.Exception));
            };
            _guard = new System.Windows.Forms.Timer { Interval = 50 };
            _guard.Tick += delegate { GuardTick(); };
            _guard.Start();
        }

        private static void GuardTick()
        {
            var now = DateTime.UtcNow;
            var screen = SystemInformation.VirtualScreen;
            var open = new List<Form>();
            foreach (Form f in Application.OpenForms) open.Add(f);
            foreach (var gone in new List<Form>(_onScreenSince.Keys))
                if (!open.Contains(gone)) _onScreenSince.Remove(gone);
            foreach (var gone in new List<Form>(_waitingSince.Keys))
                if (!open.Contains(gone)) _waitingSince.Remove(gone);
            foreach (var f in open)
            {
                if (f.IsDisposed || !f.Visible) { _onScreenSince.Remove(f); _waitingSince.Remove(f); continue; }
                bool box = f is ChoiceForm || f is RehearsalResultForm || f is RoundSheet || f is ThreadExceptionDialog;
                if (!box && f.Modal)
                {
                    DateTime opened;
                    if (!_waitingSince.TryGetValue(f, out opened)) _waitingSince[f] = now;
                    else if ((now - opened).TotalMilliseconds > UnansweredWindowMs)
                    {
                        lock (_stray) _stray.Add("janela esperando alguém há mais de " + UnansweredWindowMs / 1000.0 + " s, fechada pelo teste: \"" +
                                                 f.Text + "\" (" + f.GetType().Name + ")");
                        _waitingSince.Remove(f);
                        _onScreenSince.Remove(f);
                        f.Close();
                        continue;
                    }
                }
                bool seen = f.Opacity > 0.05 && screen.IntersectsWith(f.Bounds) &&
                            !(f.IsHandleCreated && Native.IsCloaked(f.Handle));
                if (!box && !seen) { _onScreenSince.Remove(f); continue; }
                DateTime since;
                if (!_onScreenSince.TryGetValue(f, out since)) { _onScreenSince[f] = now; continue; }
                double ms = (now - since).TotalMilliseconds;
                if (box && ms > UnansweredBoxMs)
                {
                    lock (_stray) _stray.Add("caixa sem resposta há mais de " + UnansweredBoxMs / 1000 + " s, fechada pelo teste: \"" + f.Text + "\" (" + f.GetType().Name + ")");
                    _onScreenSince.Remove(f);
                    f.Close();
                }
                else if (seen && ms > VisibleWindowMs && !ForegroundPromptGuardExempt3517(f) && !ReferenceDesktopGuardExempt(f) && _reported.Add(f))
                    lock (_stray) _stray.Add("janela de teste visível na tela por mais de " + VisibleWindowMs + " ms: \"" + f.Text + "\" (" + f.GetType().Name + ")");
            }
        }

        private static string StrayReport()
        {
            lock (_stray)
            {
                if (_stray.Count == 0) return null;
                return _stray[0] + (_stray.Count > 1 ? " (e mais " + (_stray.Count - 1) + ": " + string.Join(" · ", _stray.GetRange(1, _stray.Count - 1).ToArray()) + ")" : "");
            }
        }

        // The exception and where it came from in the app, not WinForms.
        private static string Describe(Exception ex)
        {
            string where = "";
            foreach (var line in (ex.StackTrace ?? "").Split('\n'))
                if (line.Contains("MacroTouch.") && !line.Contains("MacroTouch.Tests.")) { where = " em" + line.Trim().Substring(2); break; }
            return ex.GetType().Name + ": " + ex.Message + where;
        }

        private static void Assert(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(message + " (esperado " + expected + ", obtido " + actual + ")");
        }

        private static bool OwnVisibleState(Control control)
        {
            var getState = typeof(Control).GetMethod("GetState",
                BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(int) }, null);
            Assert(getState != null, "WinForms não expôs o estado interno de visibilidade");
            return (bool)getState.Invoke(control, new object[] { 0x00000002 });
        }

        private static string NewTempDir()
        {
            var path = Path.Combine(Path.GetTempPath(), "MacroTouch-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TestMacroSanitization()
        {
            var macro = new Macro
            {
                Name = "nome\0oculto",
                Target = "desktop",
                AppName = "Nome enganoso",
                AppProcess = "RobloxPlayerBeta.exe",
                AppExe = @"C:\Windows\System32\notepad.exe",
                CoordinateMode = "window",
                WindowWidth = -1,
                WindowHeight = int.MaxValue,
                Steps = new List<Step>
                {
                    null,
                    new Step
                    {
                        Kind = 99, X = int.MaxValue, Y = int.MinValue,
                        X2 = 12, Y2 = 13, DurationMs = int.MaxValue,
                        DelayAfterMs = int.MaxValue,
                        Path = new List<int> { 1, 2, 50, 3, 4, 10, 7 }
                    },
                    new Step
                    {
                        KindValue = StepKind.Hold, X = 20, Y = 30,
                        X2 = 999, Y2 = 999, DurationMs = int.MaxValue,
                        DelayAfterMs = -10
                    }
                }
            };

            macro.SanitizedForImport();
            Assert(macro.HadUnsafeInput, "entrada perigosa deveria ser sinalizada");
            Equal(2, macro.Steps.Count, "passo nulo deveria ser removido");
            Equal(StepKind.Tap, macro.Steps[0].KindValue, "enum inválido deveria virar clique");
            Equal(Macro.MaxCoordinate, macro.Steps[0].X, "X deveria ser limitado");
            Equal(Macro.MinCoordinate, macro.Steps[0].Y, "Y deveria ser limitado");
            Equal(Macro.MaxDelayAfterMs, macro.Steps[0].DelayAfterMs, "delay deveria ser limitado");
            Equal(Macro.MaxStepDurationMs, macro.Steps[1].DurationMs, "hold deveria ser limitado");
            Equal(macro.Steps[1].X, macro.Steps[1].X2, "hold não pode terminar em outro ponto");
            Equal("", macro.AppExe, "import não pode confiar no executável do remetente");
            Equal("robloxplayerbeta", macro.AppName, "nome importado deve vir do processo validado");
            Equal("screen", macro.CoordinateMode, "retângulo inválido deve cair no modo legado seguro");

            string normalized;
            Assert(!Macro.TryNormalizeLocalExecutablePath(@"\\servidor\share\evil.exe", out normalized), "UNC foi aceito");
            Assert(!Macro.TryNormalizeLocalExecutablePath(@"C:\temp\evil.exe:payload", out normalized), "ADS foi aceito");
            Assert(!Macro.TryNormalizeLocalExecutablePath(@"C:\temp\CON.exe", out normalized), "nome DOS reservado foi aceito");
        }

        private static void TestMacroSaveAndRecovery()
        {
            var dir = NewTempDir();
            try
            {
                var path = Path.Combine(dir, "macro.json");
                var macro = new Macro
                {
                    Name = "primeiro",
                    Target = "desktop",
                    Steps = new List<Step> { new Step { KindValue = StepKind.Tap, X = 10, Y = 20, DelayAfterMs = 30 } }
                };
                macro.Save(path);
                macro.Name = "segundo";
                macro.Save(path);
                var loaded = Macro.Load(path);
                Assert(loaded != null, "roundtrip não carregou");
                Equal("segundo", loaded.Name, "replace não gravou a versão nova");
                Equal(1, loaded.Steps.Count, "passos mudaram no roundtrip");
                Equal(0, Directory.GetFiles(dir, "*.tmp").Length, "temporário ficou para trás");
                Equal(0, Directory.GetFiles(dir, "*.recovery.bak").Length, "backup ficou após commit completo");

                var before = File.ReadAllBytes(path);
                bool failed = false;
                using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    macro.Name = "não pode entrar";
                    try { macro.Save(path); }
                    catch (IOException) { failed = true; }
                }
                Assert(failed, "destino bloqueado deveria fazer o save falhar");
                var after = File.ReadAllBytes(path);
                Assert(BytesEqual(before, after), "save falho alterou o arquivo anterior");

                var missing = Path.Combine(dir, "ausente.json");
                var recovery = missing + ".aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.recovery.bak";
                macro.Name = "recuperado";
                macro.Save(recovery);
                var recovered = Macro.Load(missing);
                Assert(recovered != null && recovered.Name == "recuperado", "backup válido não foi recuperado");
                Assert(File.Exists(recovery), "leitura de recuperação apagou a única cópia");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void TestUniqueLongNames()
        {
            var name = new string('A', 60);
            var first = new Macro
            {
                Name = name,
                Steps = new List<Step> { new Step { KindValue = StepKind.Tap, X = 1, Y = 1 } }
            };
            var second = first.Clone();
            second.Steps[0].X = 99;
            string path1 = null, path2 = null;
            try
            {
                path1 = MacroLibrary.Save(first, name);
                path2 = MacroLibrary.Save(second, name);
                Assert(!string.Equals(path1, path2, StringComparison.OrdinalIgnoreCase),
                       "nome longo apontou duas gravações para o mesmo arquivo");
                Equal(1, Macro.Load(path1).Steps[0].X, "segunda gravação sobrescreveu a primeira");
                Equal(99, Macro.Load(path2).Steps[0].X, "segunda gravação não foi preservada");
            }
            finally
            {
                if (!string.IsNullOrEmpty(path1) && File.Exists(path1)) File.Delete(path1);
                if (!string.IsNullOrEmpty(path2) && File.Exists(path2)) File.Delete(path2);
            }
        }

        private static void TestPortableSettings()
        {
            var macroDir = Path.Combine(Settings.Dir, "Macros");
            Directory.CreateDirectory(macroDir);
            var macroPath = Path.Combine(macroDir, "portatil.json");
            File.WriteAllText(macroPath, "{}");
            if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath);
            try
            {
                var settings = new Settings { Slot1Path = macroPath, LastMacroPath = macroPath };
                Assert(settings.Save(), "settings não salvou: " + Settings.LastSaveError);
                var raw = File.ReadAllText(Settings.FilePath);
                Assert(raw.IndexOf(Settings.Dir, StringComparison.OrdinalIgnoreCase) < 0,
                       "settings gravou caminho interno absoluto");
                var loaded = Settings.Load();
                Equal(Path.GetFullPath(macroPath), Path.GetFullPath(loaded.Slot1Path),
                      "caminho portátil não foi resolvido ao carregar");
            }
            finally
            {
                if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath);
                if (File.Exists(macroPath)) File.Delete(macroPath);
            }
        }

        private static void TestLibraryConfinement()
        {
            var external = Path.Combine(Path.GetTempPath(), "MacroTouch-victim-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(external, "nao alterar");
            try
            {
                bool rejected = false;
                try
                {
                    MacroLibrary.SaveOver(new Macro
                    {
                        Name = "tentativa",
                        Steps = new List<Step> { new Step { KindValue = StepKind.Tap, X = 1, Y = 2 } }
                    }, external);
                }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "SaveOver aceitou arquivo externo");
                Equal("nao alterar", File.ReadAllText(external), "arquivo externo foi alterado");

                File.WriteAllText(Settings.FilePath,
                    "{\"Slot1Path\":\"..\\\\outside.json\",\"Slot2Path\":\"\\\\\\\\server\\\\share\\\\evil.json\"," +
                    "\"Slot1Before\":\"Macros\\\\sub\\\\nested.json\"}");
                var loaded = Settings.Load();
                Equal("", loaded.Slot1Path, "traversal da vaga foi aceito");
                Equal("", loaded.Slot2Path, "UNC da vaga foi aceito");
                Equal("", loaded.Slot1Before, "subpasta da biblioteca foi aceita");
                Assert(!string.IsNullOrEmpty(Settings.LoadWarning), "caminhos rejeitados nao foram avisados");
            }
            finally
            {
                if (File.Exists(external)) File.Delete(external);
                if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath);
            }
        }

        private static void TestFreezeWatch()
        {
            long ticks = 0;
            var watch = new FreezeWatch { TickFrequency = 1000, ClockTicks = delegate { return ticks; } };
            var frame = VariedFrame(64, 0);
            Equal(TimeSpan.Zero, watch.Feed(frame), "primeiro frame não deveria contar");
            ticks = 500;
            Assert(watch.Feed(frame).TotalMilliseconds >= 499, "tempo monotônico não avançou");
            ticks = 2000;
            Equal(TimeSpan.Zero, watch.Feed(null), "falha de captura deveria zerar o veredito");
            ticks = 20000;
            Equal(TimeSpan.Zero, watch.Feed(frame), "tempo sem captura foi contado como tela parada");
            ticks = 21000;
            Assert(watch.Feed(frame).TotalMilliseconds >= 999, "observação não reiniciou após captura válida");
            Assert(!Snapshot.LooksLikeRealCapture(new byte[64]), "captura preta foi aceita");
            Assert(Snapshot.LooksLikeRealCapture(frame), "captura variada foi rejeitada");
        }

        private static byte[] VariedFrame(int count, int add)
        {
            var data = new byte[count];
            for (int i = 0; i < data.Length; i++) data[i] = (byte)((i + add) % 200);
            return data;
        }

        private static void TestAnchorsStayTrusted()
        {
            byte[] sample = VariedFrame(64, 0);
            var watcher = new StepAnchors(new List<Step> { new Step { X = 100, Y = 100 } });
            watcher.Sampler = delegate { return (byte[])sample.Clone(); };
            for (int i = 0; i < 11; i++) { watcher.Look(0); watcher.EndCycle(); }
            Equal(1, watcher.CheckableCount, "ponto estável não virou referência");

            sample = VariedFrame(64, 60);
            for (int i = 0; i < 25; i++) { watcher.Look(0); watcher.EndCycle(); }
            Equal(1, watcher.CheckableCount, "referência se autodesativou depois de falhas");
            Assert(watcher.FailStreak >= StepAnchors.FailCyclesToAct, "sequência de falhas foi apagada");
        }

        private static void TestCoordinateTransform()
        {
            var step = new Step
            {
                X = 1, Y = 2, X2 = 3, Y2 = 4,
                Path = new List<int> { 5, 6, 7, 8, 9, 10 },
                Drag = new List<int> { 11, 12, 13 }
            };
            Player.TransformCoordinates(new List<Step> { step },
                delegate(int x, int y) { return new Point(x + 100, y - 50); });
            Equal(101, step.X, "origem não foi mapeada");
            Equal(-48, step.Y, "origem Y não foi mapeada");
            Equal(103, step.X2, "destino não foi mapeado");
            Equal(105, step.Path[0], "path não foi mapeado");
            Equal(-44, step.Path[1], "path Y não foi mapeado");
            Equal(7, step.Path[2], "timestamp do path mudou");
            Equal(111, step.Drag[0], "drag não foi mapeado");
            Equal(13, step.Drag[2], "timestamp do drag mudou");
        }

        private static void TestClientCoordinatePersistence()
        {
            var dir = NewTempDir();
            try
            {
                var path = Path.Combine(dir, "client.json");
                var macro = new Macro
                {
                    Name = "janela cliente",
                    Target = "desktop",
                    CoordinateMode = "client",
                    WindowLeft = -1500,
                    WindowTop = 80,
                    WindowWidth = 1200,
                    WindowHeight = 675,
                    AppName = "Roblox",
                    AppProcess = "RobloxPlayerBeta.exe",
                    Steps = new List<Step>
                    {
                        new Step { KindValue = StepKind.Tap, X = -900, Y = 400, DelayAfterMs = 25 }
                    }
                };

                macro.Sanitized();
                Equal("client", macro.CoordinateMode,
                    "sanitizacao removeu modo client valido");
                macro.Save(path);
                var loaded = Macro.Load(path);
                Assert(loaded != null, "macro client nao carregou apos save");
                Equal("client", loaded.CoordinateMode, "save/load perdeu modo client");
                Equal(-1500, loaded.WindowLeft, "save/load alterou origem X client");
                Equal(80, loaded.WindowTop, "save/load alterou origem Y client");
                Equal(1200, loaded.WindowWidth, "save/load alterou largura client");
                Equal(675, loaded.WindowHeight, "save/load alterou altura client");

                var invalidSize = loaded.Clone();
                invalidSize.WindowWidth = 0;
                invalidSize.Sanitized();
                Equal("screen", invalidSize.CoordinateMode,
                    "client com retangulo invalido nao caiu para screen");
                Equal(0, invalidSize.WindowWidth,
                    "fallback de client invalido manteve largura enganosa");
                Equal(0, invalidSize.WindowHeight,
                    "fallback de client invalido manteve altura enganosa");

                var invalidMode = loaded.Clone();
                invalidMode.CoordinateMode = "client ";
                invalidMode.Sanitized();
                Equal("screen", invalidMode.CoordinateMode,
                    "modo de coordenada desconhecido foi aceito");
                Equal(0, invalidMode.WindowWidth,
                    "modo desconhecido manteve metadados relativos ativos");

                var wrongTarget = loaded.Clone();
                wrongTarget.Target = "emulator";
                wrongTarget.Sanitized();
                Equal("screen", wrongTarget.CoordinateMode,
                    "emulador aceitou metadados client de desktop");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static void TestAutoClickCompatibility()
        {
            var dir = NewTempDir();
            try
            {
                var path = Path.Combine(dir, "autoclick-antigo.json");
                File.WriteAllText(path,
                    "{\"Name\":\"Macro antigo\",\"Target\":\"desktop\",\"Kind\":\"autoclick\"," +
                    "\"IntervalMs\":735,\"Button\":\"right\",\"AppName\":\"Roblox\"," +
                    "\"AppProcess\":\"RobloxPlayerBeta.exe\",\"Steps\":[]," +
                    "\"AppExe\":\"C:\\\\Games\\\\RobloxPlayerBeta.exe\"}");

                var loaded = Macro.Load(path);
                Assert(loaded != null, "autoclique antigo nao carregou");
                Assert(loaded.IsAutoClick, "Kind=autoclick antigo nao foi preservado");
                Equal(735, loaded.IntervalMs, "intervalo do autoclique antigo mudou");
                Equal("right", loaded.Button, "botao do autoclique antigo mudou");
                Equal("Roblox", loaded.AppName, "nome do binding do autoclique mudou");
                Equal("robloxplayerbeta.exe", loaded.AppProcess,
                    "processo do binding do autoclique mudou");
                Equal(@"C:\Games\RobloxPlayerBeta.exe", loaded.AppExe,
                    "executavel local do binding do autoclique mudou");
                Equal(0, loaded.Steps.Count, "autoclique carregado ganhou passos");

                var misleadingName = new Macro { Name = "Autoclique", Kind = "steps", Target = "desktop" };
                misleadingName.Sanitized();
                Assert(!misleadingName.IsAutoClick,
                    "nome Autoclique determinou o tipo sem Kind=autoclick");

                var ordinaryName = Macro.NewAutoClick();
                ordinaryName.Name = "Pesca noturna";
                ordinaryName.Sanitized();
                Assert(ordinaryName.IsAutoClick,
                    "nome comum removeu Kind=autoclick");

                Assert(new LibraryEntry { IsAutoClick = true }.Usable,
                    "autoclique sem passos foi classificado como inutilizavel");
                Assert(new LibraryEntry { Steps = 1 }.Usable,
                    "macro com passos foi classificado como inutilizavel");
                Assert(!new LibraryEntry { IsAutoClick = true, Broken = true }.Usable,
                    "autoclique quebrado foi classificado como utilizavel");
                Assert(!new LibraryEntry().Usable,
                    "macro vazio foi classificado como utilizavel");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static void TestUnifiedModeSelection()
        {
            var emulator = new Macro { Target = "emulator" };
            var desktop = new Macro { Target = "desktop" };
            var auto = Macro.NewAutoClick();

            Equal(0, MainForm.ModeIndexFor(emulator, false),
                "Emulador deve ser o primeiro modo");
            Equal(1, MainForm.ModeIndexFor(desktop, true),
                "Tela do PC deve ser o segundo modo");
            Equal(2, MainForm.ModeIndexFor(auto, false),
                "Autoclique deve ser o terceiro modo mesmo com outro contexto selecionado");
            Equal("desktop", auto.Target,
                "Autoclique continua usando Target válido; não deve gravar 'autoclick' em Settings");

            Assert(MainForm.MacroMatchesTarget(emulator, "emulator"),
                "macro do emulador deve poder ser restaurado no modo Emulador");
            Assert(!MainForm.MacroMatchesTarget(desktop, "emulator"),
                "pedir Emulador não pode restaurar um macro de PC");
            Assert(!MainForm.MacroMatchesTarget(auto, "desktop"),
                "autoclique não pode ser confundido com macro de PC");
            Equal("desktop", desktop.Target,
                "consultar outro modo não pode reclassificar coordenadas do arquivo");

            Assert(MainForm.ModeCanShareWith(1, emulator, true),
                "macro de PC deve poder dividir as vagas com Emulador");
            Assert(MainForm.ModeCanShareWith(2, emulator, true),
                "Autoclique deve poder dividir as vagas com Emulador");
            Assert(!MainForm.ModeCanShareWith(0, emulator, true),
                "duas vagas de Emulador devem ser recusadas");
            Assert(!MainForm.ModeCanShareWith(1, auto, true),
                "dois modos que controlam o mouse devem ser recusados");
            Assert(MainForm.ModeCanShareWith(0, auto, true),
                "Emulador deve poder dividir as vagas com Autoclique");
            Assert(MainForm.ModeCanShareWith(0, auto, false),
                "uma vaga vazia não deve bloquear a escolha de modo");

            Equal(1, MainForm.SlotHeaderActionFor(true, 1, true, true),
                "vaga ocupada deve primeiro remover apenas sua automação");
            Equal(2, MainForm.SlotHeaderActionFor(true, 1, false, true),
                "segunda vaga vazia pode ser fechada estruturalmente");
            Equal(0, MainForm.SlotHeaderActionFor(true, 0, false, true),
                "a primeira vaga vazia nunca pode ser excluída");
            Equal(0, MainForm.SlotHeaderActionFor(true, 1, true, false),
                "nenhuma ação de vaga deve aparecer durante execução");
        }

        private static void TestUnifiedModeLayout()
        {
            ResetFormState();
            using (var form = new MainForm())
            {
                var type = typeof(MainForm);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var modes = (Segmented)type.GetField("segWhere", flags).GetValue(form);
                var swap = (IconButton)type.GetField("btnSwap", flags).GetValue(form);
                var remove = (IconButton)type.GetField("btnClearSlot", flags).GetValue(form);
                var add = (IconButton)type.GetField("btnAddSlot", flags).GetValue(form);
                var slotsCard = type.GetField("cardSlots", flags).GetValue(form);
                var selCard = type.GetField("cardSel", flags).GetValue(form);
                var modeRow = type.GetField("rowMode", flags).GetValue(form);
                // (With nothing chosen, the first page has the window.)
                var slots = (Array)type.GetField("_slots", flags).GetValue(form);
                var first = slots.GetValue(0);
                first.GetType().GetField("Macro").SetValue(first, StepsMacro("Um só", "desktop"));
                InvokeForm(form, "RefreshAll", new Type[0]);

                // 3.0: the three modes live in the drawer (Como rodar · Modo),
                // Tirar daqui in the header of the two sides, Trocar among the
                // tiles of the card; one side or two, they stay where they are.
                // 3.6: the two sides show only when there are two; alone, the
                // card has the window, with Rodar outro junto under it.
                Equal(3, modes.Items.Count, "o seletor deve mostrar exatamente três modos");
                Equal("Emulador", modes.Items[0], "primeiro modo incorreto");
                Equal("Tela do PC", modes.Items[1], "segundo modo incorreto");
                Equal("Autoclique", modes.Items[2], "terceiro modo incorreto");
                Assert(OwnVisibleState(modes) && object.ReferenceEquals(modes.Parent, modeRow), "o seletor de modo deve ficar na gaveta, na linha Modo");
                Assert(object.ReferenceEquals(remove.Parent, slotsCard), "Tirar daqui deve ficar no cabeçalho dos dois lados");
                Assert(object.ReferenceEquals(swap.Parent, selCard) && OwnVisibleState((Control)selCard), "Trocar deve ficar no cartão do macro escolhido");
                Assert(!OwnVisibleState((Control)slotsCard), "com um macro só, o cartão dos dois lados não devia aparecer");
                Assert(OwnVisibleState(add) && object.ReferenceEquals(add.Parent, type.GetField("pnlMain", flags).GetValue(form)),
                    "Rodar outro junto deve aparecer, fora do cartão, com um macro só");

                var second = slots.GetValue(1);
                second.GetType().GetField("Used", BindingFlags.Instance | BindingFlags.Public)
                    .SetValue(second, true);
                type.GetMethod("ApplyLayout", flags, null, new Type[0], null).Invoke(form, null);

                Assert(OwnVisibleState(modes), "os três modos devem continuar visíveis com dois lados");
                Assert(object.ReferenceEquals(swap.Parent, selCard) && object.ReferenceEquals(remove.Parent, slotsCard),
                    "Tirar daqui e Trocar não devem mudar de lugar com dois lados");
                Assert(!OwnVisibleState(add), "Rodar outro junto deve sumir quando o segundo lado já existe");
                Assert(OwnVisibleState((Control)slotsCard) && OwnVisibleState((Control)type.GetField("slotRow1", flags).GetValue(form)),
                    "a linha do segundo lado não apareceu");
            }
        }

        private static void TestWindowGeometry()
        {
            var recorded = new Rectangle(-1200, 100, 1280, 720);
            var moved = new Rectangle(200, 300, 1280, 720);
            var resized = new Rectangle(50, 60, 1920, 1080);
            var rounded = new Rectangle(50, 60, 1919, 1080);
            var incompatible = new Rectangle(50, 60, 1024, 768);

            Equal(WindowGeometryChange.Unchanged, WindowGeometry.Classify(recorded, recorded),
                "retângulo idêntico não foi reconhecido");
            Equal(WindowGeometryChange.Translation, WindowGeometry.Classify(recorded, moved),
                "movimento puro não foi reconhecido");
            Equal(WindowGeometryChange.ProportionalResize, WindowGeometry.Classify(recorded, resized),
                "resize 16:9 não foi reconhecido");
            Equal(WindowGeometryChange.ProportionalResize, WindowGeometry.Classify(recorded, rounded),
                "arredondamento de um pixel deveria preservar a proporção");
            Equal(WindowGeometryChange.IncompatibleResize, WindowGeometry.Classify(recorded, incompatible),
                "mudança para 4:3 deveria ser incompatível");
            Equal(WindowGeometryChange.Invalid, WindowGeometry.Classify(Rectangle.Empty, moved),
                "retângulo vazio foi aceito");

            Point mapped;
            Assert(WindowGeometry.TryMapPoint(recorded, moved, new Point(-1200, 100), out mapped),
                "origem válida não foi mapeada");
            Equal(new Point(200, 300), mapped, "tradução alterou o ponto local");
            Assert(WindowGeometry.TryMapPoint(recorded, moved, new Point(79, 819), out mapped),
                "último pixel válido não foi mapeado");
            Equal(new Point(1479, 1019), mapped, "tradução não preservou o último pixel");
            Assert(WindowGeometry.TryMapPoint(recorded, resized, new Point(-560, 460), out mapped),
                "ponto central não foi escalado");
            Equal(new Point(1010, 600), mapped, "escala proporcional calculada incorretamente");

            mapped = new Point(7, 8);
            Assert(!WindowGeometry.TryMapPoint(recorded, moved, new Point(80, 819), out mapped),
                "ponto fora da área gravada foi aceito");
            Equal(Point.Empty, mapped, "falha de faixa ajustou silenciosamente o ponto");
            Assert(!WindowGeometry.TryMapPoint(recorded, incompatible, new Point(-560, 460), out mapped),
                "resize incompatível foi mapeado");

            Point logical;
            Assert(WindowGeometry.TryMapPointBack(recorded, resized, new Point(1010, 600), out logical),
                "mapeamento inverso de ponto proporcional falhou");
            Equal(new Point(-560, 460), logical,
                "mapeamento inverso nao recuperou o ponto gravado");
            Assert(!WindowGeometry.TryMapPointBack(recorded, resized, new Point(49, 60), out logical),
                "mapeamento inverso aceitou ponto fora da janela atual");

            // Exercise WindowMappedInput only through its pure coordinate
            // boundary. No action reaches SendInput or moves the real cursor.
            var mappedInput = new WindowMappedInput(new DesktopInput(), recorded, resized);
            Assert(mappedInput.TryScreenToLogical(new Point(1010, 600), out logical),
                "adaptador nao converteu tela para coordenada logica");
            Equal(new Point(-560, 460), logical,
                "adaptador converteu tela para coordenada logica errada");
            Assert(!mappedInput.TryScreenToLogical(new Point(49, 60), out logical),
                "adaptador aceitou ponto fora da area atual");
            Assert(!mappedInput.SetCurrentBounds(incompatible),
                "adaptador aceitou resize incompativel");
            Assert(mappedInput.TryScreenToLogical(new Point(1010, 600), out logical),
                "resize rejeitado corrompeu a geometria anterior");
            Equal(new Point(-560, 460), logical,
                "resize rejeitado alterou silenciosamente o mapeamento");
            Assert(mappedInput.SetCurrentBounds(moved),
                "adaptador rejeitou movimento puro");
            Assert(mappedInput.TryScreenToLogical(new Point(840, 660), out logical),
                "adaptador nao atualizou apos movimento puro");
            Equal(new Point(-560, 460), logical,
                "movimento puro alterou a coordenada logica");

            var handle = new IntPtr(42);
            long wait = WindowGeometry.ToStopwatchTicks(TimeSpan.FromMilliseconds(100));
            var tracker = new WindowGeometryTracker(2, TimeSpan.FromMilliseconds(100));
            var first = tracker.Observe(new WindowGeometrySnapshot(handle, recorded, 1000));
            Assert(!first.IsStable && first.MatchingSamples == 1,
                "primeira amostra não pode ser estável");
            var tooSoon = tracker.Observe(new WindowGeometrySnapshot(handle, recorded, 1000 + wait - 1));
            Assert(!tooSoon.IsStable && tooSoon.MatchingSamples == 2,
                "contagem sozinha ignorou o tempo mínimo");
            var stable = tracker.Observe(new WindowGeometrySnapshot(handle, recorded, 1000 + wait));
            Assert(stable.IsStable && stable.Change == WindowGeometryChange.Unchanged,
                "geometria repetida não estabilizou");
            var changed = tracker.Observe(new WindowGeometrySnapshot(handle, moved, 1001 + wait));
            Assert(!changed.IsStable && changed.Change == WindowGeometryChange.Translation &&
                changed.MatchingSamples == 1, "movimento não reiniciou a estabilidade");
            var otherWindow = new WindowGeometrySnapshot(new IntPtr(43), moved, 1002 + wait);
            Equal(WindowGeometryChange.Invalid,
                WindowGeometry.Classify(new WindowGeometrySnapshot(handle, moved, 1001 + wait), otherWindow),
                "handles diferentes foram tratados como a mesma janela");
        }

        private static void TestApprovedCursorPoint()
        {
            var expected = new Point(500, 300);
            Assert(DesktopInput.SameApprovedPoint(expected, expected),
                "o ponto exato precisa continuar autorizado");
            Assert(DesktopInput.SameApprovedPoint(expected, new Point(501, 299)),
                "um pixel de arredondamento do SendInput deve ser tolerado");
            Assert(DesktopInput.SameApprovedPoint(expected, new Point(502, 298)),
                "dois pixels de arredondamento (monitores com escala diferente) devem ser tolerados");
            Assert(!DesktopInput.SameApprovedPoint(expected, new Point(503, 300)),
                "movimento horizontal físico deve bloquear o clique");
            Assert(!DesktopInput.SameApprovedPoint(expected, new Point(500, 303)),
                "movimento vertical físico deve bloquear o clique");
            Assert(!DesktopInput.SameApprovedPoint(
                    new Point(int.MinValue, int.MinValue), new Point(int.MaxValue, int.MaxValue)),
                "a comparação não pode estourar em coordenadas extremas");
        }

        // ------------------------------------------------------------------
        // 2.9.2: a bound game survives its own updates

        private static void TestGameIdentityByProcessName()
        {
            string exeName = Process.GetCurrentProcess().ProcessName + ".exe";
            var macro = new Macro
            {
                Target = "desktop",
                AppName = "Teste",
                AppProcess = exeName.ToLowerInvariant(),
                // The recorded path no longer exists, as after a game update.
                AppExe = Path.Combine(Path.GetTempPath(), "MacroTouch-versao-que-nao-existe", exeName)
            };
            Assert(MainForm.AppIsRunning(macro),
                "processo em execução foi dado como fechado só porque o caminho gravado sumiu");
            using (var probe = new QuietForm())
            {
                var handle = probe.Handle;
                Assert(MainForm.WindowMatches(macro, handle),
                    "janela do processo certo não casou pelo nome quando o caminho gravado sumiu");
            }
            var other = new Macro { Target = "desktop", AppName = "Nada", AppProcess = "processo-inexistente-xyz.exe" };
            Assert(!MainForm.AppIsRunning(other), "processo inexistente foi dado como aberto");
        }

        private static void TestAnchorsFollowMappedWindow()
        {
            var recorded = new Rectangle(100, 100, 800, 600);
            var moved = new Rectangle(400, 250, 800, 600);
            var mapped = new WindowMappedInput(new DesktopInput(), recorded, moved);
            Point now;
            Assert(mapped.TryMapPoint(new Point(150, 160), out now), "ponto gravado não foi mapeado");
            Equal(new Point(450, 310), now, "ponto não seguiu a janela movida");

            // Look() asks Locate where the step is now; null means "cannot
            // sample at the moment" and nothing may be learned from it.
            var steps = new List<Step> { new Step { X = 150, Y = 160 } };
            var blind = new StepAnchors(steps);
            var asked = new List<int>();
            blind.Locate = delegate(int i) { asked.Add(i); return null; };
            blind.Sampler = delegate { return VariedFrame(64, 0); };
            for (int c = 0; c < 12; c++) { blind.Look(0); blind.EndCycle(); }
            Equal(12, asked.Count, "Locate não foi consultado a cada olhada");
            Equal(0, blind.CheckableCount, "amostra aprendida sem posição válida");

            var following = new StepAnchors(steps);
            following.Locate = delegate(int i)
            {
                Point p;
                return mapped.TryMapPoint(new Point(steps[i].X, steps[i].Y), out p) ? p : (Point?)null;
            };
            following.Sampler = delegate { return VariedFrame(64, 0); };
            for (int c = 0; c < 12; c++) { following.Look(0); following.EndCycle(); }
            Equal(1, following.CheckableCount, "ponto mapeado não virou referência");
        }

        private static void TestIconButtonNeverCutsCaption()
        {
            bool icon, hint;
            IconButton.Arrange(200, 60, 26, 40, out icon, out hint);
            Assert(icon && hint, "com espaço de sobra, ícone e dica devem ficar");
            IconButton.Arrange(100, 60, 26, 40, out icon, out hint);
            Assert(icon && !hint, "sem espaço para tudo, a dica cai primeiro");
            IconButton.Arrange(70, 60, 26, 40, out icon, out hint);
            Assert(!icon && !hint, "sem espaço para o ícone, ele cai depois da dica");
            var b = new IconButton { Caption = "Remover", Width = 90 };
            Assert(b.MinimumWidthForCaption <= 90, "\"Remover\" precisa caber em 90 px sem ícone");
        }

        private static void TestShortReasonAndDiscardPrompt()
        {
            string detail;
            string reason = Player.DescribeDesktopFailure(true, 0, out detail);
            Assert(reason.Length <= 24 && detail.Length > 40, "motivo de alvo bloqueado não é curto com detalhe longo");
            reason = Player.DescribeDesktopFailure(false, 0, out detail);
            Assert(reason.Length <= 24 && detail.Length > 40, "motivo de SendInput não é curto com detalhe longo");
            Player.DescribeDesktopFailure(true, 7, out detail);
            Assert(detail.StartsWith("Passo 7: ", StringComparison.Ordinal), "o detalhe não diz em qual passo parou: " + detail);
            Assert(EditorForm.NeedsDiscardPrompt(true, false), "alteração pendente sem pergunta");
            Assert(!EditorForm.NeedsDiscardPrompt(true, true), "salvar não pode perguntar");
            Assert(!EditorForm.NeedsDiscardPrompt(false, false), "sem alteração não pode perguntar");
        }

        private static void TestAutoClickTimeLimitRemoved()
        {
            var m = Macro.NewAutoClick();
            m.LoopMode = "time";
            m.MaxMinutes = 30;
            m.Sanitized();
            Equal("infinite", m.LoopMode, "autoclique manteve limite de tempo sem lugar para editá-lo");
            Assert(m.HadUnsafeInput, "remoção do limite não foi avisada");
            var fresh = Macro.NewAutoClick();
            fresh.Sanitized();
            Assert(!fresh.HadUnsafeInput, "autoclique novo foi marcado como ajustado");
        }

        // ------------------------------------------------------------------
        // 2.9.2: the three modes behave like tabs

        private static Macro StepsMacro(string name, string target)
        {
            var m = new Macro { Name = name, Target = target, Resolution = target == "desktop" ? "1366x768" : "1280x720",
                                Speed = 1, LoopMode = "infinite", MaxMinutes = 60 };
            for (int i = 0; i < 5; i++)
                m.Steps.Add(new Step { X = 100 + i * 50, Y = 200, X2 = 100 + i * 50, Y2 = 200, DelayAfterMs = 500 });
            return m;
        }

        private static void ResetFormState()
        {
            // Every MainForm test starts from factory settings; the library
            // (the test binary's Macros folder) is shared and disposable.
            if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath);
        }

        private static object InvokeForm(MainForm form, string name, Type[] types, params object[] args)
        {
            var mi = typeof(MainForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, types, null);
            Assert(mi != null, "método não encontrado: " + name);
            return mi.Invoke(form, args);
        }

        private static T FormField<T>(MainForm form, string name)
        {
            var fi = typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(fi != null, "campo não encontrado: " + name);
            return (T)fi.GetValue(form);
        }

        private static string SelectedPath(MainForm form)
        {
            var slots = FormField<Array>(form, "_slots");
            int sel = FormField<int>(form, "_sel");
            var slot = slots.GetValue(sel);
            return (string)slot.GetType().GetField("Path").GetValue(slot);
        }

        private static void TestModeMemory()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("PC lembrado", "desktop"), "memoria-pc");
            string emu = MacroLibrary.Save(StepsMacro("Emulador lembrado", "emulator"), "memoria-emu");
            var one = new[] { typeof(string) };
            var none = new Type[0];
            try
            {
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", one, pc);
                    Equal(pc, SelectedPath(form), "macro de PC não entrou na vaga");
                    InvokeForm(form, "SwitchMacroMode", one, "emulator");
                    Equal("", SelectedPath(form), "modo Emulador sem memória deveria ficar vazio");
                    InvokeForm(form, "LoadIntoSelected", one, emu);
                    InvokeForm(form, "SwitchMacroMode", one, "desktop");
                    Equal(pc, SelectedPath(form), "voltar para Tela do PC não trouxe o macro de volta");
                    InvokeForm(form, "SwitchMacroMode", one, "emulator");
                    Equal(emu, SelectedPath(form), "voltar para Emulador não trouxe o macro de volta");
                    // Tirar daqui means gone from this slot: switching away and back stays empty.
                    InvokeForm(form, "ClearSelectedSlot", none);
                    Equal("", SelectedPath(form), "Tirar daqui não esvaziou a vaga");
                    InvokeForm(form, "SwitchMacroMode", one, "desktop");
                    Equal(pc, SelectedPath(form), "Tirar daqui no Emulador apagou a memória da Tela do PC");
                    InvokeForm(form, "SwitchMacroMode", one, "emulator");
                    Equal("", SelectedPath(form), "macro removido voltou sozinho");
                }
                // The memory survives a restart through settings.json.
                using (var form = new MainForm())
                {
                    InvokeForm(form, "SwitchMacroMode", one, "desktop");
                    Equal(pc, SelectedPath(form), "memória por modo não sobreviveu ao reinício");
                }
            }
            finally { ResetFormState(); }
        }

        // 3.0: the settings topics, the library and the help are pages of the
        // rail. Choosing one leaves exactly that page on screen, in the core's
        // place, with its name in the title bar; Controle brings the core back.
        // (Up to 2.9 this group checked the tabs of the settings dialog: the
        // first click used to leave "Teclas" up on top of the others.)
        private static void TestSettingsTabsSwitch()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(200);
                    var pages = FormField<System.Collections.IDictionary>(form, "_pages");
                    var pnlMain = FormField<Control>(form, "pnlMain");
                    var pnlPages = FormField<Control>(form, "pnlPages");
                    int coreW = form.ClientSize.Width;
                    Assert(pages.Count == 8, "o trilho devia ter 8 páginas, tem " + pages.Count);
                    foreach (var key in new[] { "janela", "aorodar", "aparencia", "teclas", "setravar", "biblioteca", "ajuda", "fluxos", "janela" })
                    {
                        InvokeForm(form, "GoToPage", new[] { typeof(string) }, key);
                        PumpFor(120);
                        foreach (System.Collections.DictionaryEntry de in pages)
                            Assert(OwnVisibleState((Control)de.Value) == ((string)de.Key == key),
                                "com a página " + key + " escolhida, a página " + de.Key + " está " +
                                (OwnVisibleState((Control)de.Value) ? "visível" : "escondida"));
                        Assert(OwnVisibleState(pnlPages) && !OwnVisibleState(pnlMain), "o miolo continuou na tela com a página " + key);
                        var page = (PageBase)pages[key];
                        Equal(page.Title, form.Bar.Subtitle, "título da página na barra");
                        Assert(form.ClientSize.Width > coreW, "a janela não cresceu para a página " + key);
                    }
                    InvokeForm(form, "GoToPage", new[] { typeof(string) }, "controle");
                    PumpFor(120);
                    Assert(OwnVisibleState(pnlMain) && !OwnVisibleState(pnlPages), "Controle não trouxe o miolo de volta");
                    Equal("", form.Bar.Subtitle, "a barra continuou com o nome de uma página");
                    Equal(coreW, form.ClientSize.Width, "a janela não voltou à largura do Controle");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int msg, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        private static void PumpFor(int ms)
        {
            var until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(5); }
        }

        private static IEnumerable<Control> Tree(Control root)
        {
            yield return root;
            foreach (Control c in root.Controls)
                foreach (var d in Tree(c)) yield return d;
        }

        // Handles for a whole tree, hidden parts included: a page never shown
        // has none, and the probes below talk to windows.
        private static void CreateHandles(Control root)
        {
            var create = typeof(Control).GetMethod("CreateControl", BindingFlags.Instance | BindingFlags.NonPublic,
                                                   null, new[] { typeof(bool) }, null);
            Assert(create != null, "WinForms não expôs CreateControl(bool)");
            create.Invoke(root, new object[] { true });
        }

        // Whether a window paints when Windows erases it. That paint goes
        // straight to the screen, outside the window's buffer, fill first and
        // backdrop after; with an image background the eye catches it half
        // done whenever part of the window is uncovered.
        private static bool PaintsOnErase(Control c)
        {
            int w = Math.Max(1, c.Width), h = Math.Max(1, c.Height);
            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                var sentinel = Color.FromArgb(255, 3, 141, 59);
                using (var g = Graphics.FromImage(bmp)) g.Clear(sentinel);
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { SendMessage(c.Handle, 0x0014 /* WM_ERASEBKGND */, hdc, IntPtr.Zero); }
                    finally { g.ReleaseHdc(hdc); }
                }
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                                        System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                try
                {
                    int want = sentinel.ToArgb() & 0xFFFFFF;
                    for (int y = 0; y < h; y += 3)
                        for (int x = 0; x < w; x += 3)
                            if ((System.Runtime.InteropServices.Marshal.ReadInt32(data.Scan0, y * data.Stride + x * 4) & 0xFFFFFF) != want)
                                return true;
                    return false;
                }
                finally { bmp.UnlockBits(data); }
            }
        }

        // Up to 2.9.3 the settings pages, the tab area, the background zones
        // and the main window's two layouts were plain Panels: uncovered (a
        // tab switch, the fader stepping aside, a button hidden) they painted
        // in the erase, and with an image background the screen showed a dark
        // block or the picture without its veil for a frame. Every window of
        // the app is probed, hidden parts included.
        private static void TestNothingPaintsOnErase()
        {
            // The probe first: a plain see-through Panel does paint there, and
            // the container that replaced it does not.
            using (var host = new ChromeForm { Opacity = 0, ShowInTaskbar = false })
            {
                var plain = new Panel { BackColor = Color.Transparent, Bounds = new Rectangle(10, 50, 100, 60) };
                var clear = new ClearPanel { Bounds = new Rectangle(120, 50, 100, 60) };
                host.Controls.Add(plain);
                host.Controls.Add(clear);
                host.Show();
                Application.DoEvents();
                Assert(PaintsOnErase(plain), "a sonda não vê um Panel comum pintando no apagamento (o teste não provaria nada)");
                Assert(!PaintsOnErase(clear), "ClearPanel pinta no apagamento");
                host.Hide();
            }

            ResetFormState();
            try
            {
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var macro = new Macro { Target = "desktop", Resolution = "1920x1080" };
                macro.Steps.Add(new Step { X = 150, Y = 150, X2 = 150, Y2 = 150, DelayAfterMs = 500 });
                using (var main = new MainForm())
                using (var choice = new ChoiceForm(theme, settings, "Título", "Mensagem", new[] { "Ok" },
                                                   new[] { ButtonRole.Accent }, null, null))
                using (var overlay = new OverlayForm())
                using (var editor = new EditorForm(macro, null, overlay, theme, settings,
                           delegate { return RenderSurface.Desktop(new Rectangle(0, 0, 1920, 1080)); }, null))
                {
                    int probed = 0;
                    foreach (Form f in new Form[] { main, choice, editor })
                    {
                        f.Opacity = 0;
                        f.ShowInTaskbar = false;
                        f.Show();
                        Application.DoEvents();
                        // 3.0: the settings, the library and the help are pages
                        // of the main window; each is visited so its tree is laid out.
                        if (f == main)
                        {
                            foreach (var key in new[] { "biblioteca", "fluxos", "teclas", "aorodar", "setravar", "janela", "aparencia", "ajuda", "controle" })
                                InvokeForm(main, "GoToPage", new[] { typeof(string) }, key);
                            InvokeForm(main, "SetDrawer", new[] { typeof(bool) }, true);
                            Application.DoEvents();
                        }
                        CreateHandles(f);
                        foreach (var c in Tree(f))
                        {
                            // A native edit box paints its own solid colour,
                            // which is also how it ends up looking.
                            if (c is TextBoxBase) continue;
                            Assert(!PaintsOnErase(c), f.GetType().Name + ": " + Describe(c) +
                                (c.Parent != null ? " em " + Describe(c.Parent) : "") +
                                " pinta direto na tela quando é descoberto (fora do buffer da janela)");
                            probed++;
                        }
                        f.Hide();
                    }
                    Assert(probed > 150, "poucos controles sondados (" + probed + "): a árvore das janelas não foi percorrida");
                }
            }
            finally { ResetFormState(); }
        }

        private sealed class PaintCounter : NativeWindow
        {
            public int Paints;
            public PaintCounter(Control c) { AssignHandle(c.Handle); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x000F) Paints++;   // WM_PAINT
                base.WndProc(ref m);
            }
        }

        private sealed class BareUserPaint : Control
        {
            public BareUserPaint() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); }
            protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Enabled ? Color.Green : Color.Gray); }
        }

        // WinForms repaints a user-painted control on the spot when Enabled
        // changes, and on a composited window that paints the whole window as
        // it stands. A mode switch disables some buttons half way through
        // moving others: the screen showed that half-done layout for a frame
        // or two. The kit's controls wait for the regular paint.
        private static void TestEnabledChangeWaitsForPaint()
        {
            using (var host = new ChromeForm { Opacity = 0, ShowInTaskbar = false })
            {
                var bare = new BareUserPaint { Bounds = new Rectangle(10, 50, 80, 30) };
                var button = new IconButton { Caption = "Ok", Bounds = new Rectangle(100, 50, 100, 30) };
                var label = new TextLabel { Text = "Texto", Bounds = new Rectangle(210, 50, 100, 30) };
                host.Controls.Add(bare);
                host.Controls.Add(button);
                host.Controls.Add(label);
                host.Show();
                PumpFor(250);
                var window = new PaintCounter(host);
                var bareCount = new PaintCounter(bare);
                var buttonCount = new PaintCounter(button);
                var labelCount = new PaintCounter(label);
                try
                {
                    // The probe: WinForms' own immediate repaint is visible to it.
                    bare.Enabled = false;
                    Assert(bareCount.Paints + window.Paints > 0,
                        "a sonda não vê a repintura imediata do WinForms (o teste não provaria nada)");
                    PumpFor(150);

                    int before = window.Paints + buttonCount.Paints + labelCount.Paints;
                    button.Enabled = false;
                    label.Enabled = false;
                    Equal(before, window.Paints + buttonCount.Paints + labelCount.Paints,
                        "mudar Enabled repintou a janela no meio da mudança");
                    Assert(!IsWindowEnabled(button.Handle), "o botão continuou habilitado para o Windows");
                    int buttonBefore = buttonCount.Paints;
                    PumpFor(200);
                    Assert(buttonCount.Paints > buttonBefore, "o botão não se repintou desabilitado depois");

                    buttonBefore = buttonCount.Paints;
                    button.Enabled = true;
                    Equal(buttonBefore, buttonCount.Paints, "reabilitar repintou no meio da mudança");
                    PumpFor(200);
                    Assert(buttonCount.Paints > buttonBefore, "o botão não se repintou habilitado depois");
                    Assert(IsWindowEnabled(button.Handle), "o botão não voltou a aceitar clique");
                }
                finally
                {
                    window.ReleaseHandle();
                    bareCount.ReleaseHandle();
                    buttonCount.ReleaseHandle();
                    labelCount.ReleaseHandle();
                }
                host.Hide();
            }
        }

        // 3.0: a page of the rail replaces the core and the window grows; the
        // new page reaches the screen in one step (the cover goes up once the
        // whole change is done, showing the page already with its own name),
        // never control by control. Up to 2.9 this group watched the tabs of
        // the settings dialog change under the fader.
        private static void TestFaderCoversBeforeSwitch()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(300);
                    var cover = FormField<PageFader>(form, "cover");
                    var pnlPages = FormField<Control>(form, "pnlPages");
                    var pages = FormField<System.Collections.IDictionary>(form, "_pages");
                    int shown = 0;
                    var seen = new List<string>();
                    EventHandler count = delegate
                    {
                        if (!cover.Visible) return;
                        shown++;
                        seen.Add(form.Bar.Subtitle + "|" + (cover.Bounds == pnlPages.Bounds ? "páginas" : "outra área"));
                    };
                    cover.VisibleChanged += count;
                    try
                    {
                        foreach (var key in new[] { "aparencia", "teclas", "biblioteca", "janela" })
                        {
                            shown = 0;
                            seen.Clear();
                            InvokeForm(form, "GoToPage", new[] { typeof(string) }, key);
                            PumpFor(250);
                            Equal(1, shown, "a página " + key + " não entrou na tela de uma vez");
                            Equal(((PageBase)pages[key]).Title + "|páginas", seen[0], "a cobertura subiu antes de a troca terminar");
                            Assert(!cover.Visible, "a cobertura ficou na tela depois da troca");
                        }
                    }
                    finally { cover.VisibleChanged -= count; }
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // A click during a fade: the next one starts from the blend on screen.
        // It used to jump to the whole outgoing page first.
        private static void TestFaderRestartsFromBlend()
        {
            using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(200, 120) })
            {
                var a = new Panel { BackColor = Color.FromArgb(255, 0, 0), Bounds = new Rectangle(0, 0, 100, 80) };
                var b = new Panel { BackColor = Color.FromArgb(0, 0, 255), Bounds = a.Bounds, Visible = false };
                var c = new Panel { BackColor = Color.FromArgb(0, 255, 0), Bounds = a.Bounds, Visible = false };
                var fader = new PageFader { DurationMs = 60000 };   // stands still while the test looks
                host.Controls.AddRange(new Control[] { a, b, c, fader });
                host.Show();
                PumpFor(100);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                fader.Run(a, b);
                typeof(PageFader).GetField("_t", flags).SetValue(fader, 0.5);   // half way: A shows at a quarter
                fader.Run(b, c);
                var start = (Bitmap)typeof(PageFader).GetField("_from", flags).GetValue(fader);
                Assert(start != null, "o fade novo não começou");
                var px = start.GetPixel(50, 40);
                Assert(px.R > 30 && px.R < 110 && px.B > 150 && px.B < 225 && px.G < 20,
                    "o clique no meio do fade recomeçou de uma página inteira, não do que estava na tela (" + px + ")");
                Assert(OwnVisibleState(c) && !OwnVisibleState(b) && !OwnVisibleState(a), "ficaram as páginas erradas");
                host.Hide();
            }
        }

        // Emulador <-> Autoclique relays the main window (rows swap, Gravar
        // goes): it reaches the screen in one step, not control by control.
        private static void TestLayoutPresentedAtOnce()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(400);
                    var cover = FormField<PageFader>(form, "cover");
                    var seg = FormField<Segmented>(form, "segWhere");
                    var status = FormField<TextLabel>(form, "lblStatus");
                    int shown = 0;
                    var titles = new List<string>();
                    // It goes up once the whole change is done: the title is
                    // already the new one, or the picture it shows is half old.
                    EventHandler count = delegate { if (cover.Visible) { shown++; titles.Add(status.Text); } };
                    cover.VisibleChanged += count;
                    try
                    {
                        seg.SelectedIndex = 2;
                        PumpFor(300);
                        Equal(2, seg.SelectedIndex, "o modo não mudou para Autoclique");
                        Equal(1, shown, "o relayout do Autoclique não entrou na tela de uma vez");
                        Equal("Pronto para rodar", titles[0], "a janela nova entrou na tela antes de a mudança terminar");
                        Assert(!cover.Visible, "a cobertura ficou na tela");
                        shown = 0;
                        titles.Clear();
                        string before = status.Text;
                        seg.SelectedIndex = 0;
                        PumpFor(300);
                        Equal(0, seg.SelectedIndex, "o modo não voltou para Emulador");
                        Equal(1, shown, "a volta ao Emulador não entrou na tela de uma vez");
                        Assert(titles[0] != before, "a volta entrou na tela antes de a mudança terminar (título ainda \"" + titles[0] + "\")");
                        Assert(!cover.Visible, "a cobertura ficou na tela na volta");
                    }
                    finally { cover.VisibleChanged -= count; }

                    // While the cover is up nothing under it paints: the
                    // controls repaint once, after it steps aside.
                    var pnlMain = FormField<Panel>(form, "pnlMain");
                    var cardSel = FormField<Card>(form, "cardSel");
                    var btnPlay = FormField<IconButton>(form, "btnPlay");
                    var counters = new[] { new PaintCounter(pnlMain), new PaintCounter(cardSel), new PaintCounter(btnPlay) };
                    try
                    {
                        pnlMain.Invalidate(true);
                        cover.Present(pnlMain);
                        foreach (var k in counters)
                            Equal(0, k.Paints, "algo sob a cobertura se pintou enquanto ela estava na tela");
                        PumpFor(200);
                        foreach (var k in counters)
                            Assert(k.Paints > 0, "um controle não se repintou depois que a cobertura saiu");
                    }
                    finally { foreach (var k in counters) k.ReleaseHandle(); }
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static void ClickControl(Control c)
        {
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            click.Invoke(c, new object[] { EventArgs.Empty });
        }

        // Clicks a button whose click may open a modal box; the box is read
        // (title and text) and closed as soon as it shows. Null: no box.
        private static string[] ClickAndReadBox(Control button)
        {
            string[] seen = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    var texts = new List<string> { box.Text };
                    foreach (var c in Tree(box)) { var t = c as TextLabel; if (t != null) texts.Add(t.Text); }
                    seen = texts.ToArray();
                    box.Close();
                    watch.Stop();
                    return;
                }
            };
            watch.Start();
            try { ClickControl(button); }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        private static EditorForm NewEditor(Macro macro, OverlayForm overlay, Func<RenderSurface> locate)
        {
            var settings = new Settings();
            var editor = Quiet<EditorForm>(delegate { return new EditorForm(macro, null, overlay, Theme.Resolve(settings), settings, locate, null); });
            editor.ShowInTaskbar = false;
            return editor;
        }

        // A window for a test, transparent and built without the fade-in.
        // The fade takes the opacity back to what it was when the window was
        // built, so a window the test had made transparent showed up on the
        // screen of whoever was at the machine.
        private static T Quiet<T>(Func<T> make) where T : Form
        {
            bool was = ChromeForm.NoFade;
            ChromeForm.NoFade = true;
            try
            {
                var form = make();
                form.Opacity = 0;
                return form;
            }
            finally { ChromeForm.NoFade = was; }
        }

        // Closes an editor with pending changes the way a person would: X,
        // then "Descartar" in the question that follows. Returns the texts
        // of that question (null: none came). Closing it with a bare Close()
        // left the question up, waiting for someone to click.
        private static string[] CloseDiscarding(EditorForm editor)
        {
            string[] seen = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    var texts = new List<string> { box.Text };
                    IconButton discard = null;
                    foreach (var c in Tree(box))
                    {
                        var t = c as TextLabel;
                        if (t != null) texts.Add(t.Text);
                        var b = c as IconButton;
                        if (b != null && b.Caption == "Descartar") discard = b;
                    }
                    seen = texts.ToArray();
                    if (discard != null) ClickControl(discard);
                    else box.Close();
                    return;
                }
            };
            watch.Start();
            try { editor.Close(); }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        // "Editar na tela não abre nada": when the map cannot appear, the
        // reason went to the hint line at the foot of the editor, and the
        // click looked dead. Now a box says it, with what to do.
        private static void TestOnScreenRefusalIsVisible()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = 150, Y = 150, X2 = 150, Y2 = 150, DelayAfterMs = 500 });
            using (var overlay = new OverlayForm())
            {
                // Opened without the game as recorded: the main window's reason,
                // and the step the editor needs to see the game again.
                using (var editor = NewEditor(macro, overlay, delegate { return null; }))
                {
                    editor.OfflineReason = MainForm.EditorMovedReason;
                    editor.Show();
                    PumpFor(150);
                    var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(editor);
                    foreach (var name in new[] { "btnShowAll", "btnShow" })
                    {
                        var seen = ClickAndReadBox((Control)typeof(EditorForm).GetField(name, flags).GetValue(editor));
                        Assert(seen != null, name + ": nenhum aviso apareceu (o clique parecia não fazer nada)");
                        Assert(Array.IndexOf(seen, MainForm.EditorMovedReason + EditorForm.ReopenToSeeTheGame) >= 0,
                            name + ": o aviso não trouxe o motivo real e o que fazer: " + string.Join(" | ", seen));
                        Equal(MainForm.EditorMovedReason, hint.Text, name + ": linha de dica");
                        Assert(!(bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(editor), "entrou no modo na tela sem o jogo");
                    }
                    editor.Close();
                }
                // Minimized now: the live reason, without the reopen step.
                var minimized = RenderSurface.Desktop(new Rectangle(-4000, -4000, 800, 600));
                minimized.Minimized = true;
                using (var editor = NewEditor(macro, overlay, delegate { return minimized; }))
                {
                    editor.Show();
                    PumpFor(150);
                    var seen = ClickAndReadBox((Control)typeof(EditorForm).GetField("btnShowAll", flags).GetValue(editor));
                    Assert(seen != null && Array.IndexOf(seen, EditorForm.MinimizedReason(true)) >= 0,
                        "janela minimizada: o aviso não disse isso: " + (seen == null ? "(nenhum)" : string.Join(" | ", seen)));
                    editor.Close();
                }
                // Another resolution than the recording's.
                using (var editor = NewEditor(macro, overlay, delegate { return RenderSurface.Desktop(new Rectangle(-4000, -4000, 640, 480)); }))
                {
                    editor.Show();
                    PumpFor(150);
                    var seen = ClickAndReadBox((Control)typeof(EditorForm).GetField("btnShowAll", flags).GetValue(editor));
                    Assert(seen != null && Array.IndexOf(seen, EditorForm.ResolutionChangedReason("800x600", "640x480")) >= 0,
                        "resolução diferente: o aviso não disse isso: " + (seen == null ? "(nenhum)" : string.Join(" | ", seen)));
                    editor.Close();
                }
            }

            // The whole way, from the main window: an old macro (fixed screen
            // positions, tied to a game) opened in Passos with the game closed.
            MacroLibrary.Ensure();
            var old = new Macro { Target = "desktop", Resolution = "1366x768", AppProcess = "jogo-que-nao-roda-no-teste.exe", AppName = "Jogo" };
            old.Steps.Add(new Step { X = 300, Y = 300, X2 = 300, Y2 = 300, DelayAfterMs = 500 });
            string path = MacroLibrary.Save(old, "editar-na-tela-sem-jogo");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(300);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Equal(path, SelectedPath(form), "o macro antigo não entrou na vaga");
                    string[] seen = null;
                    string failure = null;
                    var drive = new System.Windows.Forms.Timer { Interval = 50 };
                    drive.Tick += delegate
                    {
                        EditorForm ed = null;
                        foreach (Form f in Application.OpenForms) { ed = f as EditorForm; if (ed != null) break; }
                        if (ed == null || !ed.Visible) return;
                        drive.Stop();
                        try { seen = ClickAndReadBox((Control)typeof(EditorForm).GetField("btnShowAll", flags).GetValue(ed)); }
                        catch (Exception ex) { failure = ex.ToString(); }
                        ed.Close();
                    };
                    drive.Start();
                    try { InvokeForm(form, "OpenEditor", new Type[0]); }
                    finally { drive.Stop(); drive.Dispose(); }
                    Assert(failure == null, "roteiro do editor falhou: " + failure);
                    Assert(seen != null, "pela janela principal: Editar na tela não mostrou aviso nenhum");
                    // The editor looks for the game again on every click, so the
                    // box says to click again, not to reopen the Passos.
                    Assert(Array.IndexOf(seen, MainForm.EditorOfflineReason(false) + EditorForm.TryAgainToSeeTheGame) >= 0,
                        "pela janela principal: o aviso não disse que o jogo não está aberto: " + string.Join(" | ", seen));
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // The main window stays above everything ("Ficar por cima") and
        // covered part of the game while its points were moved on screen. It
        // steps aside while the map is up and returns with the list, or when
        // the editor closes in the middle of it.
        private static void TestMainWindowStepsAside()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = 150, Y = 150, X2 = 150, Y2 = 150, DelayAfterMs = 500 });
            macro.Steps.Add(new Step { X = 300, Y = 200, X2 = 300, Y2 = 200, DelayAfterMs = 500 });
            // The game area sits off the screen, so the map never covers anything real.
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(new Rectangle(-4000, -4000, 800, 600)); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                // Out of the way by cloaking, not hiding: a window that
                // changed size and is hidden comes back with parts of its
                // first paint lost (see-through until repainted).
                Func<bool> aside = delegate { return main.Visible && Native.IsCloaked(main.Handle); };
                Func<bool> back = delegate { return main.Visible && !Native.IsCloaked(main.Handle); };
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    editor.Show(main);
                    PumpFor(150);
                    ClickControl((Control)typeof(EditorForm).GetField("btnShowAll", flags).GetValue(editor));
                    PumpFor(100);
                    Assert((bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(editor), "o modo na tela não abriu");
                    Assert(aside(), "a janela principal continuou na frente do jogo (ou foi escondida em vez de encoberta): visível=" +
                        main.Visible + ", encoberta=" + Native.IsCloaked(main.Handle));
                    // Visible for WinForms is not enough: a cloaked owner hides
                    // what it owns, and the palette vanished from the screen
                    // with no way to save or leave (2.9.7).
                    Assert(editor.Visible && !Native.IsCloaked(editor.Handle),
                        "a paleta foi encoberta junto com a janela principal: some da tela e não dá para salvar nem sair");
                    ClickControl((Control)typeof(EditorForm).GetField("btnVisualBack", flags).GetValue(editor));
                    PumpFor(100);
                    Assert(!(bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(editor), "o Voltar não saiu do modo na tela");
                    Assert(back(), "a janela principal não voltou com a lista");
                    Assert(!Native.IsCloaked(editor.Handle), "a lista voltou encoberta");
                    Assert(Native.GetWindow(editor.Handle, Native.GW_OWNER) == main.Handle,
                        "a lista voltou sem a janela principal como dona (pode ficar atrás dela)");

                    ClickControl((Control)typeof(EditorForm).GetField("btnShowAll", flags).GetValue(editor));
                    PumpFor(100);
                    Assert(aside(), "a janela principal não saiu da frente na segunda vez");
                    Assert(!Native.IsCloaked(editor.Handle), "a paleta foi encoberta na segunda vez");
                    editor.Close();
                    PumpFor(100);
                }
                Assert(back(), "o editor fechou no meio da edição na tela e a janela principal não voltou");
                main.Hide();
            }
        }

        // The palette of "Editar na tela" cut "Voltar" and "Desfazer" down to
        // "Vol…" and "Desf…": fixed widths, and no layout check ever looked at
        // the editor. It also had no way to add a click. Every palette button
        // now gets its icon and whole caption (both captions of the scope
        // button), both editor screens are checked, and "Adicionar clique"
        // puts a step in the middle of the game, right after the selected one.
        private static void TestVisualPaletteFitsAndAdds()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            for (int i = 0; i < 3; i++)
                macro.Steps.Add(new Step { X = 100 + i * 100, Y = 150, X2 = 100 + i * 100, Y2 = 150, DelayAfterMs = 500 });
            // The game area sits off the screen, so the map never covers anything real.
            var game = new Rectangle(-4000, -4000, 800, 600);
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(game); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    editor.NewStepArea = game;
                    editor.Show(main);
                    PumpFor(150);
                    Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(editor); };
                    var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(editor)).Steps;
                    var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(editor);
                    CheckLayout(editor, "Passos do macro");

                    ClickControl(btn("btnShowAll"));
                    PumpFor(100);
                    Assert((bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(editor), "o modo na tela não abriu");
                    string[] palette = { "btnVisualBack", "btnVisualPrev", "btnVisualNext", "btnVisualAdd", "btnVisualScope",
                                         "btnVisualUndo", "btnVisualCancel", "btnVisualSave" };
                    // A thin strip: no margin above 8 px around the buttons and the hint.
                    int eight = (int)Math.Round(8 * editor.DeviceDpi / 96.0);
                    var hintLine = (TextLabel)typeof(EditorForm).GetField("lblVisualHint", flags).GetValue(editor);
                    int rightmost = 0;
                    foreach (var name in palette) rightmost = Math.Max(rightmost, btn(name).Right);
                    int padLeft = btn("btnVisualBack").Left, padTop = btn("btnVisualBack").Top - editor.Bar.Bottom;
                    int padRight = editor.ClientSize.Width - rightmost, padBottom = editor.ClientSize.Height - hintLine.Bottom;
                    Assert(padLeft <= eight && padTop <= eight && padRight <= eight && padBottom <= eight,
                        "a paleta tem espaço demais: esquerda " + padLeft + ", topo " + padTop + ", direita " + padRight +
                        ", embaixo " + padBottom + " (máximo " + eight + ")");
                    for (int pass = 0; pass < 2; pass++)
                    {
                        CheckLayout(editor, "Editar na tela" + (pass == 1 ? ", com \"Mostrar todos\"" : ""));
                        foreach (var name in palette)
                        {
                            var b = btn(name);
                            Assert(b.Width >= b.WidthForIconAndCaption, name + " tem " + b.Width + " px; ícone e \"" + b.Caption +
                                "\" inteiros precisam de " + b.WidthForIconAndCaption);
                        }
                        ClickControl(btn("btnVisualScope"));   // "Só este" <-> "Mostrar todos"
                        PumpFor(50);
                    }
                    Assert(btn("btnVisualScope").Caption == "Só este", "o escopo não voltou para \"Só este\" depois de dois cliques");

                    list.SelectedIndex = 1;
                    ClickControl(btn("btnVisualAdd"));
                    PumpFor(50);
                    Assert(steps.Count == 4, "\"Adicionar clique\" na paleta não criou o passo (passos: " + steps.Count + ")");
                    Assert(list.SelectedIndex == 2, "o passo novo não ficou selecionado logo depois do passo 2 (selecionado: " + list.SelectedIndex + ")");
                    Assert(game.Contains(steps[2].X, steps[2].Y), "o passo novo caiu fora do jogo: " + steps[2].X + "," + steps[2].Y);
                    Assert(overlay.Showing && overlay.Editing, "o mapa não continuou aberto para arrastar o passo novo");
                    var hint = (TextLabel)typeof(EditorForm).GetField("lblVisualHint", flags).GetValue(editor);
                    Assert(hint.Text.Contains("adicionado"), "a paleta não disse onde o passo novo foi parar: " + hint.Text);
                    CheckLayout(editor, "Editar na tela, depois de adicionar");
                    ClickControl(btn("btnVisualUndo"));
                    PumpFor(50);
                    Assert(steps.Count == 3, "Desfazer não tirou o passo adicionado (passos: " + steps.Count + ")");

                    // A narrow screen: the palette goes to two rows and still fits.
                    int need = (int)typeof(EditorForm).GetMethod("LayoutVisualPalette", flags).Invoke(editor, new object[] { 700 });
                    editor.ClientSize = new Size(need, hint.Bottom + 8);
                    Assert(need <= 700, "numa tela de 700 px a paleta pede " + need + " px");
                    Assert(btn("btnVisualScope").Top > btn("btnVisualBack").Top, "a paleta não foi para duas linhas numa tela estreita");
                    CheckLayout(editor, "Editar na tela, tela estreita (duas linhas)");
                    var asked = CloseDiscarding(editor);
                    Assert(asked != null && asked[0] == "Descartar alterações?",
                        "fechar com o passo adicionado e desfeito não perguntou se descarta: " + (asked == null ? "(nenhuma caixa)" : string.Join(" | ", asked)));
                    PumpFor(100);
                }
                main.Hide();
            }
        }

        // The map is see-through wherever it is magenta. A custom accent of
        // magenta made the markers and the trails invisible, and with nothing
        // to grab the shield took every click.
        private static void TestOverlayMagentaAccent()
        {
            var theme = Theme.Resolve(new Settings { AccentHex = "#FF00FF" });
            Equal(Color.Magenta.ToArgb(), theme.Accent.ToArgb(), "a cor principal do teste não é o magenta: o caso não exerce nada");
            var steps = new List<Step>
            {
                new Step { X = -3900, Y = -3850, X2 = -3900, Y2 = -3850, DelayAfterMs = 500,
                           Path = new List<int> { -3990, -3990, 0, -3950, -3900, 40, -3900, -3850, 80 } }
            };
            using (var overlay = new OverlayForm())
            {
                overlay.ShowSteps(RenderSurface.Desktop(new Rectangle(-4000, -4000, 800, 600)), steps, -1, 0, theme, 0, true);
                PumpFor(50);
                using (var bmp = new Bitmap(overlay.Width, overlay.Height))
                {
                    overlay.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    int key = Color.Magenta.ToArgb();
                    // Anything but the key around a point: something is drawn there.
                    Func<int, int, bool> drawn = delegate(int x, int y)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (bmp.GetPixel(x - overlay.Left + dx, y - overlay.Top + dy).ToArgb() != key) return true;
                        return false;
                    };
                    Assert(drawn(-3900, -3850 - 12), "o marcador saiu na cor transparente do mapa: some da tela e não dá para arrastar");
                    Assert(drawn(-3925, -3875), "o trajeto saiu na cor transparente do mapa");
                }
                overlay.HideOverlay();
            }
        }

        // A click on a marker only selects it. It used to leave a Desfazer
        // step that changed nothing and marked the macro as changed (so
        // closing asked about discarding). Only an accepted drop becomes a
        // Desfazer step; a drop refused and put back does not either.
        private static void TestClickWithoutDragKeepsUndo()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            for (int i = 0; i < 3; i++)
                macro.Steps.Add(new Step { X = -3900 + i * 100, Y = -3850, X2 = -3900 + i * 100, Y2 = -3850, DelayAfterMs = 500 });
            var game = new Rectangle(-4000, -4000, 800, 600);
            bool windowMoved = false;   // the game window moves during the last drag
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(windowMoved ? new Rectangle(-3990, -4000, 800, 600) : game); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    editor.Show(main);
                    PumpFor(150);
                    Func<string, Control> ctl = delegate(string name) { return (Control)typeof(EditorForm).GetField(name, flags).GetValue(editor); };
                    var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(editor)).Steps;
                    var undo = (ICollection)typeof(EditorForm).GetField("_undo", flags).GetValue(editor);
                    ClickControl(ctl("btnShowAll"));
                    PumpFor(100);
                    Assert((bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(editor), "o modo na tela não abriu");
                    var down = typeof(Control).GetMethod("OnMouseDown", flags);
                    var move = typeof(Control).GetMethod("OnMouseMove", flags);
                    var up = typeof(Control).GetMethod("OnMouseUp", flags);
                    Func<int, Point> marker = delegate(int i) { return new Point(steps[i].X - overlay.Left, steps[i].Y - overlay.Top); };
                    // The map's own mouse handling, from press to release.
                    Action<Point, Point> drag = delegate(Point from, Point to)
                    {
                        down.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 1, from.X, from.Y, 0) });
                        if (to != from) move.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 0, to.X, to.Y, 0) });
                        up.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 1, to.X, to.Y, 0) });
                        PumpFor(30);
                    };

                    drag(marker(1), marker(1));
                    Assert(undo.Count == 0 && !editor.Changed,
                        "clicar no marcador sem arrastar deixou " + undo.Count + " Desfazer(es) e alterado=" + editor.Changed);

                    var before = new Point(steps[1].X, steps[1].Y);
                    drag(marker(1), new Point(marker(1).X + 40, marker(1).Y + 25));
                    Equal(new Point(before.X + 40, before.Y + 25), new Point(steps[1].X, steps[1].Y), "o arraste não moveu o passo");
                    Assert(undo.Count == 1 && editor.Changed, "o arraste aceito não virou um Desfazer (" + undo.Count + ")");
                    ClickControl(ctl("btnVisualUndo"));
                    PumpFor(30);
                    Equal(before, new Point(steps[1].X, steps[1].Y), "o Desfazer não devolveu o passo arrastado");

                    int count = undo.Count;
                    windowMoved = true;
                    drag(marker(1), new Point(marker(1).X + 40, marker(1).Y + 25));
                    PumpFor(50);
                    Equal(before, new Point(steps[1].X, steps[1].Y), "o arraste recusado não devolveu o passo");
                    Equal(count, undo.Count, "o arraste recusado deixou um Desfazer");
                    CloseDiscarding(editor);
                    PumpFor(100);
                }
                main.Hide();
            }
        }

        // "Mostrar" showed one step at a time. Now it is a switch: while it
        // is on, each step clicked in the list goes on screen or comes off,
        // several at once; the choice follows the steps when they move, and
        // the list marks which ones are showing.
        private static void TestShowSwitchPicksSteps()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            // The game area sits off the screen, so the map never covers
            // anything real; the steps are inside it, 50 px apart.
            for (int i = 0; i < 5; i++)
                macro.Steps.Add(new Step { X = -3900 + i * 50, Y = -3850, X2 = -3900 + i * 50, Y2 = -3850, DelayAfterMs = 500 });
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(new Rectangle(-4000, -4000, 800, 600)); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    editor.Show(main);
                    PumpFor(150);
                    Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(editor); };
                    var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(editor)).Steps;
                    // What the map really draws: a marker over step i, or the
                    // see-through magenta.
                    Func<int, bool> drawn = delegate(int i)
                    {
                        using (var bmp = new Bitmap(overlay.Width, overlay.Height))
                        {
                            overlay.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            var p = bmp.GetPixel(steps[i].X - overlay.Left, steps[i].Y - overlay.Top - 12);
                            return !(p.R > 230 && p.G < 30 && p.B > 230);
                        }
                    };
                    var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(editor);
                    var down = typeof(Control).GetMethod("OnMouseDown", flags);
                    // A real click on a row: the list's own mouse handling.
                    Action<int> clickRow = delegate(int i)
                    {
                        int y = list.HeaderHeight + 1 + i * list.RowHeight + list.RowHeight / 2;
                        down.Invoke(list, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 40, y, 0) });
                        PumpFor(20);
                    };
                    // The steps on the map, numbered as in the list.
                    Func<string> shown = delegate
                    {
                        if (!overlay.Showing || overlay.Only == null) return "(mapa fechado)";
                        var l = new List<int>(overlay.Only);
                        l.Sort();
                        var parts = new List<string>();
                        foreach (int k in l) parts.Add((k + 1).ToString());
                        return string.Join(",", parts.ToArray());
                    };

                    list.SelectedIndex = 0;
                    ClickControl(btn("btnShow"));
                    PumpFor(50);
                    Assert(shown() == "1", "ligado, o Mostrar deveria mostrar o passo selecionado (1); mostra " + shown());
                    Assert(btn("btnShow").Caption == "Esconder", "o botão não virou \"Esconder\" com o mapa ligado");
                    clickRow(1);
                    clickRow(2);
                    Assert(shown() == "1,2,3", "os passos clicados não foram para a tela: " + shown());
                    Assert(drawn(0) && drawn(1) && drawn(2) && !drawn(3) && !drawn(4),
                        "o mapa não desenha só os passos escolhidos: " + drawn(0) + drawn(1) + drawn(2) + drawn(3) + drawn(4));
                    Assert(list.RowShown(1) && list.RowShown(2) && !list.RowShown(3), "a lista não marca os passos que estão na tela");
                    // And the mark is drawn: the end of row 2 changes when it is taken away.
                    Func<Bitmap> snapList = delegate
                    {
                        var b = new Bitmap(list.Width, list.Height);
                        list.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        return b;
                    };
                    var mark = new Rectangle(list.Width - 30, list.HeaderHeight + 1 + list.RowHeight + 8, 20, list.RowHeight - 16);
                    using (var with = snapList())
                    {
                        var rowShown = list.RowShown;
                        list.RowShown = delegate(int i) { return false; };
                        using (var without = snapList())
                        {
                            list.RowShown = rowShown;
                            int differ = 0;
                            for (int yy = mark.Top; yy < mark.Bottom; yy++)
                                for (int xx = mark.Left; xx < mark.Right; xx++)
                                    if (with.GetPixel(xx, yy) != without.GetPixel(xx, yy)) differ++;
                            Assert(differ > 10, "a lista não desenha a marca do passo que está na tela (" + differ + " pixels diferentes)");
                        }
                    }
                    clickRow(0);
                    Assert(shown() == "2,3", "clicar de novo num passo mostrado não o tirou da tela: " + shown());
                    clickRow(3);
                    clickRow(1);
                    Assert(shown() == "3,4", "a escolha saiu errada: " + shown());

                    // Moved, a showing step keeps showing where it went.
                    list.SelectedIndex = 3;
                    ClickControl(btn("btnDown"));
                    PumpFor(30);
                    Assert(shown() == "3,5", "o passo mostrado mudou de lugar e o mapa não o acompanhou: " + shown());
                    // Removed, it leaves the map; undone, the map keeps the same places in the list.
                    list.SelectedIndex = 4;
                    ClickControl(btn("btnDelete"));
                    PumpFor(30);
                    Assert(steps.Count == 4 && shown() == "3", "o passo removido continuou no mapa: " + shown());
                    typeof(EditorForm).GetMethod("UndoLast", flags).Invoke(editor, null);
                    PumpFor(30);
                    Assert(steps.Count == 5 && shown() == "3", "depois de desfazer, o mapa mostra " + shown() + " (esperado: 3)");

                    ClickControl(btn("btnShow"));
                    PumpFor(30);
                    Assert(!overlay.Showing && btn("btnShow").Caption == "Mostrar", "\"Esconder\" não desligou o mapa");
                    clickRow(0);
                    Assert(!overlay.Showing, "com o Mostrar desligado, clicar num passo abriu o mapa");

                    // "Editar na tela" takes the map: "Mostrar" goes off.
                    ClickControl(btn("btnShow"));
                    PumpFor(30);
                    ClickControl(btn("btnShowAll"));
                    PumpFor(50);
                    Assert(!(bool)typeof(EditorForm).GetField("_showMode", flags).GetValue(editor), "Editar na tela não desligou o Mostrar");
                    var asked = CloseDiscarding(editor);
                    Assert(asked != null && asked[0] == "Descartar alterações?",
                        "fechar com passos movidos e removidos não perguntou se descarta: " + (asked == null ? "(nenhuma caixa)" : string.Join(" | ", asked)));
                    PumpFor(100);
                }
                main.Hide();
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        private const int SwHide = 0, SwShowNoActivate = 4, SwShowMinNoActive = 7;
        private const string FakeGameExe = "jogofalso-teste.exe";

        // A stand-in for the game: another process with one borderless
        // 400x300 window far off the screen, transparent and with no taskbar
        // button. It starts hidden and prints its window handle; the test
        // hides, minimizes and restores it from outside, never activating
        // it. It closes itself after a minute.
        private static string CompileFakeGame(string dir)
        {
            string src = Path.Combine(dir, "jogo.cs");
            string exe = Path.Combine(dir, FakeGameExe);
            File.WriteAllText(src,
                "using System; using System.Drawing; using System.Windows.Forms;\n" +
                "static class P { [STAThread] static void Main(string[] a) {\n" +
                "  bool framed = a.Length > 0 && a[0] == \"moldura\";\n" +
                "  var f = new Form { Text = \"jogo falso (teste)\", FormBorderStyle = framed ? FormBorderStyle.FixedSingle : FormBorderStyle.None,\n" +
                "    ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(-2600, -2600, 400, 300) };\n" +
                "  Console.WriteLine(f.Handle.ToInt64()); Console.Out.Flush();\n" +
                "  var t = new Timer { Interval = 60000 }; t.Tick += delegate { Environment.Exit(0); }; t.Start();\n" +
                "  Application.Run(); } }\n");
            string csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
            var psi = new ProcessStartInfo(csc, "/nologo /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll \"/out:" + exe + "\" \"" + src + "\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(30000);
                Assert(p.ExitCode == 0 && File.Exists(exe), "não compilou o jogo falso de teste: " + output);
            }
            return exe;
        }

        // Opens Passos from the main window and runs `script` on the editor
        // once it is on screen, inside its modal loop. The editor is made
        // transparent first (its fade-in stopped). A failure closes it
        // without saving and is reported once the dialog is gone.
        private static void DriveEditor(MainForm form, Action<EditorForm> script)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string failure = null;
            bool ran = false;
            var drive = new System.Windows.Forms.Timer { Interval = 15 };
            drive.Tick += delegate
            {
                EditorForm ed = null;
                foreach (Form f in Application.OpenForms) { ed = f as EditorForm; if (ed != null) break; }
                if (ed == null || !ed.Visible) return;
                var fade = (System.Windows.Forms.Timer)typeof(ChromeForm).GetField("_fade", flags).GetValue(ed);
                if (fade == null && ed.Opacity == 0) return;   // the fade has not started yet
                drive.Stop();
                if (fade != null) fade.Stop();
                ed.Opacity = 0;
                ran = true;
                try { script(ed); }
                catch (Exception ex)
                {
                    failure = ex.Message;
                    if (!ed.IsDisposed && ed.Visible)
                    {
                        typeof(EditorForm).GetField("_closeConfirmed", flags).SetValue(ed, true);
                        ed.Close();
                    }
                }
            };
            drive.Start();
            try { InvokeForm(form, "OpenEditor", new Type[0]); }
            finally { drive.Stop(); drive.Dispose(); }
            Assert(ran, "os Passos não abriram: " + FormField<TextLabel>(form, "lblInfo").Text);
            Assert(failure == null, failure);
        }

        // The Passos opened while the game had no single visible window
        // (minimized, say) and the game came back afterwards. Mostrar and
        // Editar na tela look for it again on the click. Found, it is as if
        // it had been there from the start: the steps and what Desfazer
        // keeps move onto the live window, a step added lands in its middle,
        // and Salvar checks against it and maps every step back to the
        // recorded window. A macro of fixed screen positions tied to the game
        // gets the same, with its steps left where they are.
        private static void TestEditorFindsGameOnClick()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // Client coordinates, recorded 50 px left of and 30 px above
            // where the game window sits during the test.
            var recorded = new Rectangle(-2650, -2630, 400, 300);
            var live = new Rectangle(-2600, -2600, 400, 300);
            var macro = new Macro
            {
                Target = "desktop", CoordinateMode = "client", Resolution = "400x300",
                AppProcess = FakeGameExe, AppName = "jogofalso-teste",
                WindowLeft = recorded.Left, WindowTop = recorded.Top,
                WindowWidth = recorded.Width, WindowHeight = recorded.Height
            };
            // The first step keeps its recorded approach. The last one sits
            // near the right edge: on the live window it falls outside the
            // recorded rectangle, so Salvar must check the live one.
            var approach = new List<int> { -2600, -2600, 0, -2570, -2550, 40, -2550, -2530, 80 };
            macro.Steps.Add(new Step { X = -2550, Y = -2530, X2 = -2550, Y2 = -2530, DelayAfterMs = 500, Path = new List<int>(approach) });
            macro.Steps.Add(new Step { X = -2500, Y = -2400, X2 = -2500, Y2 = -2400, DelayAfterMs = 500 });
            macro.Steps.Add(new Step { X = -2270, Y = -2345, X2 = -2270, Y2 = -2345, DelayAfterMs = 500 });
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(macro, "jogo-volta-depois-de-abrir");
            Func<IList<int>, string> join = delegate(IList<int> l) { return l == null ? "(nenhum)" : string.Join(",", l); };
            Func<IList<int>, int, int, List<int>> shifted = delegate(IList<int> l, int dx, int dy)
            {
                var r = new List<int>(l);
                for (int i = 0; i + 1 < r.Count; i += 3) { r[i] += dx; r[i + 1] += dy; }
                return r;
            };
            Func<string[], string> said = delegate(string[] seen) { return seen == null ? "(nenhum aviso)" : string.Join(" | ", seen); };

            string dir = NewTempDir();
            Process game = null, framed = null;
            try
            {
                string exe = CompileFakeGame(dir);
                game = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
                var line = game.StandardOutput.ReadLineAsync();
                Assert(line.Wait(15000) && line.Result != null, "o jogo falso não disse qual é a janela dele");
                var window = new IntPtr(long.Parse(line.Result));
                // Where the game window is after the change (empty: minimized or hidden).
                Func<int, Rectangle> setGame = delegate(int command)
                {
                    ShowWindow(window, command);
                    PumpFor(100);
                    WindowGeometrySnapshot snapshot;
                    return Native.IsWindowVisible(window) && WindowGeometry.TryCapture(window, out snapshot)
                        ? snapshot.ClientBounds : Rectangle.Empty;
                };

                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(300);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Equal(path, SelectedPath(form), "o macro de teste não entrou na vaga");
                    var source = (Macro)typeof(MainForm).GetProperty("_macro", flags).GetValue(form, null);

                    // Minimized when the Passos open, as with Roblox in the taskbar.
                    Assert(setGame(SwShowMinNoActive).IsEmpty && Native.IsIconic(window), "o jogo falso não minimizou");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(ed); };
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(ed);
                        var overlay = (OverlayForm)typeof(EditorForm).GetField("_overlay", flags).GetValue(ed);
                        var stX = (Stepper)typeof(EditorForm).GetField("stX", flags).GetValue(ed);
                        var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(ed);
                        Func<bool> onScreen = delegate { return (bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(ed); };
                        Equal(MainForm.EditorOfflineReason(true), ed.OfflineReason, "abriu com o jogo minimizado: motivo");

                        // Edited by the numbers meanwhile, in the recorded window's coordinates.
                        list.SelectedIndex = 0;
                        stX.Value = -2540;
                        Equal(-2540, steps[0].X, "a edição pelos números não entrou no passo 1");

                        // Still minimized at the click: says so, and to click again.
                        var seen = ClickAndReadBox(btn("btnShow"));
                        Assert(seen != null && Array.IndexOf(seen, MainForm.EditorOfflineReason(true) + EditorForm.TryAgainToSeeTheGame) >= 0,
                            "jogo ainda minimizado no clique: o aviso não trouxe o motivo e o \"clique de novo\": " + said(seen));
                        Equal(-2540, steps[0].X, "o clique sem o jogo mexeu no passo 1");

                        // Restored: the same click now shows the step on the live window.
                        Equal(live, setGame(SwShowNoActivate), "o jogo falso não voltou para onde estava");
                        seen = ClickAndReadBox(btn("btnShow"));
                        Assert(seen == null, "com o jogo de volta, o Mostrar ainda recusou: " + said(seen));
                        Assert(ed.OfflineReason == null, "o editor continuou sem o jogo: " + ed.OfflineReason);
                        Assert(overlay.Showing && overlay.Only != null && overlay.Only.Contains(0),
                            "o Mostrar não pôs o passo 1 na tela: " + hint.Text);
                        Equal(new Point(-2540 + 50, -2530 + 30), new Point(steps[0].X, steps[0].Y),
                            "o passo editado não foi para a janela ao vivo");
                        Equal(-2540 + 50, stX.Value, "os números não passaram para a janela ao vivo");
                        ClickControl(btn("btnShow"));
                        PumpFor(30);
                        Assert(!overlay.Showing, "o Esconder não desligou o mapa");

                        // Editar na tela; Desfazer takes back the edit made before the
                        // game came back, onto the live window too.
                        seen = ClickAndReadBox(btn("btnShowAll"));
                        Assert(seen == null && onScreen(), "o Editar na tela não abriu com o jogo de volta: " + said(seen));
                        ClickControl(btn("btnVisualUndo"));
                        PumpFor(30);
                        Equal(new Point(-2550 + 50, -2530 + 30), new Point(steps[0].X, steps[0].Y),
                            "o Desfazer devolveu o passo 1 fora da janela ao vivo (o que ele guardava não acompanhou)");
                        Equal(join(shifted(approach, 50, 30)), join(steps[0].Path), "o Desfazer devolveu o trajeto do passo 1 fora da janela ao vivo");

                        // A step added lands in the middle of the live window, after the selected one.
                        list.SelectedIndex = 1;
                        ClickControl(btn("btnVisualAdd"));
                        PumpFor(30);
                        Assert(steps.Count == 4 && list.SelectedIndex == 2, "o Adicionar clique não pôs o passo depois do 2 (passos: " + steps.Count + ")");
                        Equal(new Point(live.Left + live.Width / 2, live.Top + live.Height / 2), new Point(steps[2].X, steps[2].Y),
                            "o passo novo não nasceu no meio da janela ao vivo");

                        // Salvar checks the live window: the step near the edge is inside it.
                        // (A modal dialog hides only when its loop resumes, after this.)
                        ClickControl(btn("btnVisualSave"));
                        Assert(ed.Accepted && ed.DialogResult == DialogResult.OK, "o Salvar não fechou os Passos: " + hint.Text);
                    });
                    // Saved in the recorded window's coordinates: the edit undone,
                    // the approach intact, the new step in the recorded middle.
                    var saved = source.Steps;
                    Equal(4, saved.Count, "passos salvos");
                    Equal(new Point(-2550, -2530), new Point(saved[0].X, saved[0].Y), "passo 1 salvo");
                    Equal(join(approach), join(saved[0].Path), "trajeto do passo 1 salvo");
                    Equal(new Point(-2500, -2400), new Point(saved[1].X, saved[1].Y), "passo 2 salvo");
                    Equal(new Point(recorded.Left + recorded.Width / 2, recorded.Top + recorded.Height / 2), new Point(saved[2].X, saved[2].Y),
                        "passo novo salvo");
                    Equal(new Point(-2270, -2345), new Point(saved[3].X, saved[3].Y), "passo perto da borda salvo");

                    // Hidden when the Passos open, back before the first click,
                    // which goes straight to Editar na tela.
                    Assert(setGame(SwHide).IsEmpty, "o jogo falso não se escondeu");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(ed); };
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        Equal(MainForm.EditorOfflineReason(true), ed.OfflineReason, "abriu com o jogo escondido: motivo");
                        Equal(live, setGame(SwShowNoActivate), "o jogo falso não voltou para onde estava");
                        var seen = ClickAndReadBox(btn("btnShowAll"));
                        Assert(seen == null && (bool)typeof(EditorForm).GetField("_visualMode", flags).GetValue(ed),
                            "com o jogo de volta, o Editar na tela ainda recusou: " + said(seen));
                        Equal(new Point(-2550 + 50, -2530 + 30), new Point(steps[0].X, steps[0].Y), "o passo 1 não foi para a janela ao vivo");
                        ClickControl(btn("btnVisualCancel"));
                        Assert(!ed.Accepted && ed.DialogResult == DialogResult.Cancel, "o Cancelar não fechou os Passos");
                    });
                    Equal(new Point(-2550, -2530), new Point(source.Steps[0].X, source.Steps[0].Y), "cancelar mexeu no macro salvo");

                    // Fixed screen positions tied to the game (older recordings):
                    // the steps stay put, but new steps and Salvar's check follow
                    // the window once found, and what Desfazer keeps is not
                    // treated as window-relative (its approach survives). Only
                    // Mostrar here: for this kind the map covers the whole desktop,
                    // and Editar na tela would hold the clicks on it.
                    var fixedApproach = new List<int> { -2590, -2590, 0, -2570, -2570, 40, -2550, -2550, 80 };
                    var fixedMacro = new Macro { Target = "desktop", Resolution = RenderSurface.Desktop().ResolutionLabel,
                                                 AppProcess = FakeGameExe, AppName = "jogofalso-teste" };
                    fixedMacro.Steps.Add(new Step { X = -2550, Y = -2550, X2 = -2550, Y2 = -2550, DelayAfterMs = 500, Path = new List<int>(fixedApproach) });
                    fixedMacro.Steps.Add(new Step { X = -2450, Y = -2500, X2 = -2450, Y2 = -2500, DelayAfterMs = 500 });
                    string fixedPath = MacroLibrary.Save(fixedMacro, "jogo-volta-posicoes-fixas");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, fixedPath);
                    Equal(fixedPath, SelectedPath(form), "o macro de posições fixas não entrou na vaga");
                    var fixedSource = (Macro)typeof(MainForm).GetProperty("_macro", flags).GetValue(form, null);
                    Assert(setGame(SwShowMinNoActive).IsEmpty, "o jogo falso não minimizou");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(ed); };
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(ed);
                        var stX = (Stepper)typeof(EditorForm).GetField("stX", flags).GetValue(ed);
                        var stDelay = (Stepper)typeof(EditorForm).GetField("stDelay", flags).GetValue(ed);
                        var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(ed);
                        Equal(MainForm.EditorOfflineReason(true), ed.OfflineReason, "posições fixas, jogo minimizado: motivo");
                        list.SelectedIndex = 0;
                        stDelay.Value = 700;   // an edit before the game comes back, for Desfazer
                        Equal(live, setGame(SwShowNoActivate), "o jogo falso não voltou para onde estava");
                        var seen = ClickAndReadBox(btn("btnShow"));
                        Assert(seen == null && ed.OfflineReason == null, "posições fixas: com o jogo de volta, o Mostrar ainda recusou: " + said(seen));
                        Equal(new Point(-2550, -2550), new Point(steps[0].X, steps[0].Y), "posições fixas: o passo 1 mudou de lugar");
                        ClickControl(btn("btnShow"));
                        PumpFor(30);
                        typeof(EditorForm).GetMethod("UndoLast", flags).Invoke(ed, null);
                        Assert(steps[0].DelayAfterMs == 500 && join(steps[0].Path) == join(fixedApproach),
                            "posições fixas: o Desfazer não devolveu o passo 1 como estava (pausa " + steps[0].DelayAfterMs + ", trajeto " + join(steps[0].Path) + ")");
                        list.SelectedIndex = 0;
                        ClickControl(btn("btnAdd"));
                        PumpFor(30);
                        Equal(new Point(live.Left + live.Width / 2, live.Top + live.Height / 2), new Point(steps[1].X, steps[1].Y),
                            "posições fixas: o passo novo não nasceu no meio da janela do jogo");
                        StringContains(hint.Text, "no meio do jogo", "posições fixas, jogo de volta: o passo novo não disse que caiu no meio do jogo");
                        // Typed outside the game: pointed out before Salvar closes.
                        stX.Value = live.Right + 100;
                        ClickControl(btn("btnClose"));
                        Assert(!ed.Accepted && hint.Text.Contains("ficou fora da janela do jogo"),
                            "posições fixas: o Salvar aceitou um passo fora da janela do jogo: " + hint.Text);
                        stX.Value = live.Left + live.Width / 2;
                        ClickControl(btn("btnClose"));
                        Assert(ed.Accepted && ed.DialogResult == DialogResult.OK, "posições fixas: o Salvar não fechou os Passos: " + hint.Text);
                    });
                    Equal(3, fixedSource.Steps.Count, "posições fixas: passos salvos");
                    Equal(new Point(-2550, -2550), new Point(fixedSource.Steps[0].X, fixedSource.Steps[0].Y), "posições fixas: passo 1 salvo");
                    Equal(join(fixedApproach), join(fixedSource.Steps[0].Path), "posições fixas: trajeto do passo 1 salvo");
                    Equal(new Point(live.Left + live.Width / 2, live.Top + live.Height / 2), new Point(fixedSource.Steps[1].X, fixedSource.Steps[1].Y),
                        "posições fixas: passo novo salvo");

                    // Numbers typed outside the recorded window and corrected
                    // before the game came back: what Desfazer keeps from then
                    // was never checked against that window. Its points move
                    // with the window like the rest (saturating at the ends of
                    // the range the fields allow) instead of turning into 0,0.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Equal(path, SelectedPath(form), "o macro relativo não voltou para a vaga");
                    var relative = (Macro)typeof(MainForm).GetProperty("_macro", flags).GetValue(form, null);
                    Assert(setGame(SwShowMinNoActive).IsEmpty, "o jogo falso não minimizou");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(ed); };
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(ed);
                        var stX = (Stepper)typeof(EditorForm).GetField("stX", flags).GetValue(ed);
                        var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(ed);
                        Action undo = delegate { typeof(EditorForm).GetMethod("UndoLast", flags).Invoke(ed, null); };
                        list.SelectedIndex = 1;
                        stX.Value = int.MaxValue;           // the far end of the field
                        stX.Value = recorded.Right + 100;   // outside the recorded window
                        stX.Value = -2500;                  // corrected
                        Equal(live, setGame(SwShowNoActivate), "o jogo falso não voltou para onde estava");
                        var seen = ClickAndReadBox(btn("btnShow"));
                        Assert(seen == null && ed.OfflineReason == null, "com o jogo de volta, o Mostrar ainda recusou: " + said(seen));
                        ClickControl(btn("btnShow"));
                        PumpFor(30);
                        undo();
                        Equal(new Point(recorded.Right + 100 + 50, -2400 + 30), new Point(steps[1].X, steps[1].Y),
                            "o Desfazer não trouxe o número digitado fora da janela junto com a janela");
                        undo();
                        Equal(new Point(int.MaxValue, -2400 + 30), new Point(steps[1].X, steps[1].Y),
                            "o Desfazer não segurou no limite o número do fim do campo");
                        undo();
                        Equal(new Point(-2500 + 50, -2400 + 30), new Point(steps[1].X, steps[1].Y), "o último Desfazer não voltou o passo 2");
                        ClickControl(btn("btnClose"));
                        Assert(ed.Accepted && ed.DialogResult == DialogResult.OK, "o Salvar não fechou os Passos: " + hint.Text);
                    });
                    Equal(new Point(-2500, -2400), new Point(relative.Steps[1].X, relative.Steps[1].Y), "passo 2 salvo depois dos Desfazer");

                    // A window with a frame, recorded as a whole window ("window"
                    // coordinates), with a click that has its approach and a drag
                    // whose end point and drag path must move with the window too.
                    string framedExe = Path.Combine(dir, "jogofalso-moldura-teste.exe");
                    File.Copy(exe, framedExe, true);
                    framed = Process.Start(new ProcessStartInfo(framedExe, "moldura") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
                    var framedLine = framed.StandardOutput.ReadLineAsync();
                    Assert(framedLine.Wait(15000) && framedLine.Result != null, "o jogo falso com moldura não disse qual é a janela dele");
                    var framedWindow = new IntPtr(long.Parse(framedLine.Result));
                    Func<Rectangle> framedRect = delegate
                    {
                        Native.RECT r;
                        return Native.GetWindowRect(framedWindow, out r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
                    };
                    var liveW = framedRect();
                    WindowGeometrySnapshot inner;
                    Assert(WindowGeometry.TryCapture(framedWindow, out inner) && inner.ClientBounds != liveW && liveW.Width >= 100,
                        "o jogo de teste não tem moldura (janela " + liveW + "): o caso não exerce nada");
                    var recW = new Rectangle(liveW.X - 50, liveW.Y - 30, liveW.Width, liveW.Height);
                    var tapPath = new List<int> { recW.X + 60, recW.Y + 60, 0, recW.X + 100, recW.Y + 100, 60 };
                    var dragPath = new List<int> { recW.X + 150, recW.Y + 120, 0, recW.X + 220, recW.Y + 160, 120, recW.X + 300, recW.Y + 200, 240 };
                    var framedMacro = new Macro
                    {
                        Target = "desktop", CoordinateMode = "window", Resolution = liveW.Width + "x" + liveW.Height,
                        AppProcess = "jogofalso-moldura-teste.exe", AppName = "jogofalso-moldura-teste",
                        WindowLeft = recW.Left, WindowTop = recW.Top, WindowWidth = recW.Width, WindowHeight = recW.Height
                    };
                    framedMacro.Steps.Add(new Step { X = recW.X + 100, Y = recW.Y + 100, X2 = recW.X + 100, Y2 = recW.Y + 100, DelayAfterMs = 500, Path = new List<int>(tapPath) });
                    framedMacro.Steps.Add(new Step { KindValue = StepKind.Swipe, X = recW.X + 150, Y = recW.Y + 120, X2 = recW.X + 300, Y2 = recW.Y + 200,
                                                     DurationMs = 300, DelayAfterMs = 500, Drag = new List<int>(dragPath) });
                    string framedPath = MacroLibrary.Save(framedMacro, "jogo-com-moldura");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, framedPath);
                    Equal(framedPath, SelectedPath(form), "o macro da janela com moldura não entrou na vaga");
                    var framedSource = (Macro)typeof(MainForm).GetProperty("_macro", flags).GetValue(form, null);
                    ShowWindow(framedWindow, SwShowMinNoActive);
                    PumpFor(100);
                    Assert(Native.IsIconic(framedWindow), "o jogo com moldura não minimizou");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        Func<string, IconButton> btn = delegate(string name) { return (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(ed); };
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        var list = (StepList)typeof(EditorForm).GetField("list", flags).GetValue(ed);
                        var stDelay = (Stepper)typeof(EditorForm).GetField("stDelay", flags).GetValue(ed);
                        var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(ed);
                        Equal(MainForm.EditorOfflineReason(true), ed.OfflineReason, "janela com moldura minimizada: motivo");
                        ShowWindow(framedWindow, SwShowNoActivate);
                        PumpFor(100);
                        Equal(liveW, framedRect(), "o jogo com moldura não voltou para onde estava");
                        var seen = ClickAndReadBox(btn("btnShow"));
                        Assert(seen == null && ed.OfflineReason == null, "janela com moldura: com o jogo de volta, o Mostrar ainda recusou: " + said(seen));
                        Equal(new Point(recW.X + 150, recW.Y + 130), new Point(steps[0].X, steps[0].Y), "janela com moldura: o clique não foi para a janela ao vivo");
                        Equal(join(shifted(tapPath, 50, 30)), join(steps[0].Path), "janela com moldura: o trajeto do clique não acompanhou");
                        Equal(new Point(recW.X + 350, recW.Y + 230), new Point(steps[1].X2, steps[1].Y2), "janela com moldura: o fim do arraste não acompanhou");
                        Equal(join(shifted(dragPath, 50, 30)), join(steps[1].Drag), "janela com moldura: o caminho do arraste não acompanhou");
                        ClickControl(btn("btnShow"));
                        PumpFor(30);
                        list.SelectedIndex = 0;
                        stDelay.Value = 700;   // something to save, so Salvar maps every point back
                        ClickControl(btn("btnClose"));
                        Assert(ed.Accepted && ed.DialogResult == DialogResult.OK, "janela com moldura: o Salvar não fechou os Passos: " + hint.Text);
                    });
                    var fs = framedSource.Steps;
                    Equal(new Point(recW.X + 100, recW.Y + 100), new Point(fs[0].X, fs[0].Y), "janela com moldura: clique salvo");
                    Equal(join(tapPath), join(fs[0].Path), "janela com moldura: trajeto do clique salvo");
                    Equal(new Point(recW.X + 150, recW.Y + 120), new Point(fs[1].X, fs[1].Y), "janela com moldura: início do arraste salvo");
                    Equal(new Point(recW.X + 300, recW.Y + 200), new Point(fs[1].X2, fs[1].Y2), "janela com moldura: fim do arraste salvo");
                    Equal(join(dragPath), join(fs[1].Drag), "janela com moldura: caminho do arraste salvo");
                    form.Hide();
                }
            }
            finally
            {
                foreach (var p in new[] { game, framed })
                {
                    if (p == null) continue;
                    try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { }
                    p.Dispose();
                }
                try { Directory.Delete(dir, true); } catch { }
                ResetFormState();
            }
        }

        // A stand-in for an older MacroTouch: another program whose file name
        // starts with MacroTouch, product MacroTouch, version 2.8.1. With
        // "teimoso" it refuses to close.
        private static string CompileFakeOldCopy(string dir)
        {
            string src = Path.Combine(dir, "antigo.cs");
            string exe = Path.Combine(dir, "MacroTouch-antigo-teste.exe");
            File.WriteAllText(src,
                "using System; using System.Reflection; using System.Windows.Forms;\n" +
                "[assembly: AssemblyProduct(\"MacroTouch\")]\n" +
                "[assembly: AssemblyCompany(\"Adriner\")]\n" +
                "[assembly: AssemblyVersion(\"2.8.1.0\")]\n" +
                "[assembly: AssemblyFileVersion(\"2.8.1.0\")]\n" +
                "class Q : Form { protected override bool ShowWithoutActivation { get { return true; } } }\n" +
                "static class P { [STAThread] static void Main(string[] a) {\n" +
                "  var f = new Q { Text = \"MacroTouch antigo (teste)\", Opacity = 0,\n" +
                "    StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000) };\n" +
                "  if (a.Length > 0 && a[0] == \"teimoso\") f.FormClosing += delegate(object s, FormClosingEventArgs e) { e.Cancel = true; };\n" +
                "  var t = new Timer { Interval = 60000 }; t.Tick += delegate { Environment.Exit(0); }; t.Start();\n" +
                "  Application.Run(f); } }\n");
            string csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
            var psi = new ProcessStartInfo(csc, "/nologo /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll \"/out:" + exe + "\" \"" + src + "\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(30000);
                Assert(p.ExitCode == 0 && File.Exists(exe), "não compilou a cópia antiga de teste: " + output);
            }
            return exe;
        }

        // A small windowed program (invisible, far off the screen, closes
        // itself after a minute) built as `buildName`, with or without the
        // MacroTouch product name, then copied to `runName` in `dir`. It keeps
        // its taskbar button, as MacroTouch does: without one Windows reports
        // no main window, and nothing can ask it to close.
        private static string CompileFakeProgram(string dir, string buildName, bool productMacroTouch, string runName)
        {
            string sub = Path.Combine(dir, "compilado-" + Path.GetFileNameWithoutExtension(runName));
            Directory.CreateDirectory(sub);
            string src = Path.Combine(sub, "programa.cs");
            string built = Path.Combine(sub, buildName);
            File.WriteAllText(src,
                "using System; using System.Reflection; using System.Windows.Forms;\n" +
                (productMacroTouch ? "[assembly: AssemblyProduct(\"MacroTouch\")]\n[assembly: AssemblyCompany(\"Adriner\")]\n" : "") +
                "[assembly: AssemblyVersion(\"2.5.0.0\")]\n" +
                "[assembly: AssemblyFileVersion(\"2.5.0.0\")]\n" +
                "class Q : Form { protected override bool ShowWithoutActivation { get { return true; } } }\n" +
                "static class P { [STAThread] static void Main() {\n" +
                "  var f = new Q { Text = \"programa de teste\", Opacity = 0,\n" +
                "    StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000) };\n" +
                "  var t = new Timer { Interval = 60000 }; t.Tick += delegate { Environment.Exit(0); }; t.Start();\n" +
                "  Application.Run(f); } }\n");
            string csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
            var psi = new ProcessStartInfo(csc, "/nologo /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll \"/out:" + built + "\" \"" + src + "\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(30000);
                Assert(p.ExitCode == 0 && File.Exists(built), "não compilou o programa de teste " + runName + ": " + output);
            }
            string run = Path.Combine(dir, runName);
            File.Copy(built, run, true);
            return run;
        }

        // Another program whose name only starts like ours was offered to be
        // closed (and "Não" kept the right MacroTouch from opening), and a
        // copy closed while the question was up could have its process id
        // taken by another program, which would then be asked to close.
        private static void TestOtherCopyIdentity()
        {
            Assert(OtherCopies.IsMacroTouch("MacroTouch", "qualquer.exe", "Adriner"), "produto MacroTouch assinado pelo fabricante não foi aceito");
            Assert(OtherCopies.IsMacroTouch("macrotouch", "renomeado.exe", "adriner"), "a identidade não deveria depender do nome do arquivo");
            Assert(!OtherCopies.IsMacroTouch("MacroTouch", "qualquer.exe", "Outro fabricante"), "produto homônimo de outro fabricante foi aceito");
            Assert(!OtherCopies.IsMacroTouch("", "MacroTouch.exe", ""), "executável legado ambíguo foi aceito automaticamente");
            Assert(!OtherCopies.IsMacroTouch("", "MacroTouch-notas.exe", ""), "programa alheio sem produto aceito como MacroTouch");
            Assert(!OtherCopies.IsMacroTouch("Notas", "MacroTouch.exe", "Outro fabricante"), "programa de outro produto aceito como MacroTouch");
            Assert(!OtherCopies.IsMacroTouch(null, null, null), "arquivo sem identificação aceito como MacroTouch");

            string dir = NewTempDir();
            var started = new List<Process>();
            try
            {
                string foreign = CompileFakeProgram(dir, "MacroTouch-notas-teste.exe", false, "MacroTouch-notas-teste.exe");
                string legacy = CompileFakeProgram(dir, "MacroTouch.exe", false, "MacroTouch-antiga-teste.exe");
                string renamed = CompileFakeProgram(dir, "Farmador-built.exe", true, "Farmador.exe");
                var legacyInfo = FileVersionInfo.GetVersionInfo(legacy);
                Assert(string.IsNullOrEmpty(legacyInfo.ProductName) && legacyInfo.OriginalFilename == "MacroTouch.exe",
                    "a cópia antiga de teste não tem a cara das versões antes da 2.7 (produto \"" + legacyInfo.ProductName +
                    "\", nome original \"" + legacyInfo.OriginalFilename + "\"): o caso não exerce nada");
                var notes = Process.Start(foreign); started.Add(notes);
                var old = Process.Start(legacy); started.Add(old);
                var known = Process.Start(renamed); started.Add(known);
                var found = StartAndFind(known);
                Assert(found != null, "uma cópia legítima renomeada não foi encontrada");
                notes.Refresh();
                Assert(!notes.HasExited && notes.MainWindowHandle != IntPtr.Zero, "o programa alheio não abriu: o caso não exerce nada");
                foreach (var c in OtherCopies.Find())
                {
                    Assert(c.Pid != notes.Id, "o programa alheio MacroTouch-notas entrou na lista de cópias a fechar");
                    // A product-less program built as MacroTouch.exe looks like a
                    // copy from before 2.7, but any program can carry that name:
                    // it is never offered to close.
                    Assert(c.Pid != old.Id, "o programa sem produto construído como MacroTouch.exe entrou na lista de cópias a fechar");
                }

                // The id of a copy that went away now belongs to another
                // program (here the unrelated one: same id and file, another
                // start time), and nothing is sent to it.
                var stale = new OtherCopies.Copy { Pid = notes.Id, Exe = notes.MainModule.FileName, Version = "", Started = notes.StartTime.AddSeconds(-30) };
                Assert(OtherCopies.CloseAll(new[] { stale }, 3000), "uma cópia que já não existe foi dada como ainda aberta");
                PumpFor(300);
                notes.Refresh();
                Assert(!notes.HasExited, "o programa que ficou com o id da cópia recebeu o pedido de fechar");

                // From the check to the action the copy is held, so its id
                // cannot pass to another program in between. Seen from outside:
                // once it has ended, the held process says so, while a new
                // lookup by id reaches whatever the id points to then (here the
                // ended process this test still holds, which Windows refuses to
                // terminate).
                string pinned = CompileFakeProgram(dir, "Preso-built.exe", true, "Preso.exe");
                var held = Process.Start(pinned); started.Add(held);
                var heldCopy = StartAndFind(held);
                Assert(heldCopy != null, "a cópia do teste do processo preso não foi encontrada");
                var reopen = typeof(OtherCopies).GetMethod("Reopen", BindingFlags.NonPublic | BindingFlags.Static);
                using (var p = (Process)reopen.Invoke(null, new object[] { heldCopy }))
                {
                    Assert(p != null, "a cópia ainda aberta não foi reencontrada");
                    held.Kill();
                    held.WaitForExit(3000);
                    string outcome;
                    try { p.Kill(); outcome = "encerrado de novo"; }
                    catch (InvalidOperationException) { outcome = "preso"; }
                    catch (System.ComponentModel.Win32Exception ex) { outcome = "procurado de novo pelo número (" + ex.Message + ")"; }
                    Equal("preso", outcome, "o processo conferido não ficou preso até a ação");
                }

                // The real copy, still the same process, closes when asked.
                Assert(OtherCopies.CloseAll(new[] { found }, 8000), "a cópia renomeada não fechou quando pedida");
                Assert(known.HasExited, "a cópia renomeada continuou rodando");
            }
            finally
            {
                foreach (var p in started) { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { } p.Dispose(); }
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static OtherCopies.Copy StartAndFind(Process p)
        {
            var until = DateTime.Now.AddSeconds(8);
            while (DateTime.Now < until)
            {
                p.Refresh();
                if (p.MainWindowHandle != IntPtr.Zero)
                    foreach (var c in OtherCopies.Find())
                        if (c.Pid == p.Id) return c;
                Thread.Sleep(50);
            }
            return null;
        }

        // Up to 2.9.5, a second MacroTouch said "já está aberto" and quit:
        // with an older version open (from another folder, shrunk into the
        // strip), that older one stayed the one in use, and nothing said so.
        private static void TestOtherCopyIsNamedAndClosed()
        {
            Equal("2.9.6", OtherCopies.Short("2.9.6.0"), "versão lida do arquivo");
            Equal("2.7.0", OtherCopies.Short("2.7.0.0"), "versão antiga lida do arquivo");
            Equal("", OtherCopies.Short(""), "sem versão");
            Equal("", OtherCopies.Short("abc"), "versão ilegível");
            var mine = @"C:\Jogos\MacroTouch\MacroTouch.exe";
            var twin = new OtherCopies.Copy { Pid = 1, Exe = @"c:\jogos\macrotouch\MACROTOUCH.EXE", Version = "2.9.6" };
            Assert(OtherCopies.SameAsMe(twin, mine, "2.9.6"), "a mesma cópia (caixa diferente no caminho) não foi reconhecida");
            Assert(!OtherCopies.SameAsMe(new OtherCopies.Copy { Pid = 1, Exe = twin.Exe, Version = "2.9.4" }, mine, "2.9.6"),
                "outra versão na mesma pasta tratada como esta");
            Assert(!OtherCopies.SameAsMe(new OtherCopies.Copy { Pid = 1 }, mine, "2.9.6"), "cópia sem detalhes tratada como esta");
            var q = OtherCopies.Question(new[] { new OtherCopies.Copy { Pid = 1, Exe = @"C:\Downloads\MacroTouch (1)\MacroTouch.exe", Version = "2.9.2" } },
                                         mine, "2.9.6");
            Assert(q.IndexOf("versão 2.9.2, na pasta C:\\Downloads\\MacroTouch (1)", StringComparison.Ordinal) >= 0 &&
                   q.IndexOf("versão 2.9.6, na pasta C:\\Jogos\\MacroTouch", StringComparison.Ordinal) >= 0,
                "a pergunta não diz qual cópia está aberta e qual é esta: " + q);

            string dir = NewTempDir();
            try
            {
                string exe = CompileFakeOldCopy(dir);
                using (var old = Process.Start(exe))
                {
                    try
                    {
                        var found = StartAndFind(old);
                        Assert(found != null, "a cópia antiga aberta não foi encontrada");
                        Equal("2.8.1", found.Version, "versão da cópia antiga aberta");
                        Assert(string.Equals(Path.GetFullPath(exe), found.Exe, StringComparison.OrdinalIgnoreCase),
                            "pasta da cópia antiga aberta: " + found.Exe);
                        Assert(OtherCopies.CloseAll(new[] { found }, 8000), "a cópia antiga não fechou quando pedida");
                        Assert(old.HasExited, "a cópia antiga continuou rodando");
                    }
                    finally { if (!old.HasExited) old.Kill(); }
                }
                using (var stubborn = Process.Start(exe, "teimoso"))
                {
                    try
                    {
                        var found = StartAndFind(stubborn);
                        Assert(found != null, "a cópia que não fecha não foi encontrada");
                        var clock = Stopwatch.StartNew();
                        Assert(!OtherCopies.CloseAll(new[] { found }, 1500), "a cópia que se recusou a fechar foi dada como fechada");
                        Assert(clock.ElapsedMilliseconds < 5000, "a espera passou muito do prazo: " + clock.ElapsedMilliseconds + " ms");
                    }
                    finally { if (!stubborn.HasExited) { stubborn.Kill(); stubborn.WaitForExit(3000); } }
                }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // Nothing on screen said which version was running, so a person with
        // two versions on the machine could not tell which one was open.
        private static void TestVersionIsVisible()
        {
            string version = OtherCopies.MyVersion;
            Assert(version.Length > 0, "versão vazia");
            ResetFormState();
            try
            {
                using (var main = new MainForm())
                {
                    Equal("MacroTouch " + version, main.Text, "nome da janela principal (barra de tarefas, Alt+Tab)");
                    // 3.0: Ajuda is a page of the rail; its title carries the
                    // version, and so does the foot of the open rail.
                    var help = (PageBase)FormField<System.Collections.IDictionary>(main, "_pages")["ajuda"];
                    Assert(help.Title.EndsWith(" " + version, StringComparison.Ordinal), "título da Ajuda sem a versão: " + help.Title);
                    Equal(version, FormField<RailBar>(main, "rail").Version, "versão no pé do trilho");
                }
            }
            finally { ResetFormState(); }
        }

        // Sync clients (OneDrive) mark every item as a reparse point; only
        // links and junctions redirect. A real junction must stay rejected.
        private static void TestLibraryReparseRules()
        {
            Assert(!MacroLibrary.IsNameSurrogate(0x9000001Au), "marcação do OneDrive (CLOUD) tratada como atalho");
            Assert(!MacroLibrary.IsNameSurrogate(0x9000101Au), "marcação do OneDrive (CLOUD_1) tratada como atalho");
            Assert(!MacroLibrary.IsNameSurrogate(0x80000013u), "desduplicação do Windows tratada como atalho");
            Assert(MacroLibrary.IsNameSurrogate(0xA000000Cu), "link simbólico aceito");
            Assert(MacroLibrary.IsNameSurrogate(0xA0000003u), "junção aceita");

            var dir = NewTempDir();
            try
            {
                var real = Path.Combine(dir, "real");
                var link = Path.Combine(dir, "atalho");
                Directory.CreateDirectory(real);
                var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + real + "\"")
                { CreateNoWindow = true, UseShellExecute = false };
                using (var p = Process.Start(psi)) p.WaitForExit(10000);
                Assert(Directory.Exists(link), "não consegui criar a junção de teste");
                Assert(!MacroLibrary.IsRedirecting(real), "pasta comum tratada como atalho");
                Assert(MacroLibrary.IsRedirecting(link), "junção real não foi reconhecida como redirecionamento");
                File.WriteAllText(Path.Combine(real, "a.json"), "{}");
                Assert(!MacroLibrary.IsRedirecting(Path.Combine(real, "a.json")), "arquivo comum tratado como atalho");
                Directory.Delete(link);   // removes the junction only, never its target
            }
            finally { Directory.Delete(dir, true); }

            // A real reparse point that does NOT redirect, like a OneDrive
            // placeholder: Windows' app execution aliases (tag 0x8000001B).
            // The attribute alone must not reject it; its tag decides.
            var aliases = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       @"Microsoft\WindowsApps");
            string alias = null;
            if (Directory.Exists(aliases))
                foreach (var f in Directory.GetFiles(aliases, "*.exe"))
                    if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) { alias = f; break; }
            Assert(alias != null, "nenhum apelido de aplicativo do Windows encontrado para o teste");
            Assert(!MacroLibrary.IsRedirecting(alias),
                "ponto de nova análise que não redireciona (como os do OneDrive) foi recusado: " + alias);
        }

        // The key of the second slot is only registered when that slot
        // exists; comparing it anyway made Save refuse over an unused key.
        // 3.0: there is no Salvar any more; the Teclas page checks a key the
        // moment it is chosen (KeysPage.Problem). The second slot's key only
        // counts with a second slot, as before, and a key another program
        // holds is refused through the same trial registration the page uses.
        private static void TestSettingsSecondKeyRule()
        {
            // Unusual chords, so no other program on the machine holds them.
            var record = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10);
            var play = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F11);
            Func<Hotkey, bool> free = delegate { return true; };
            foreach (bool two in new[] { false, true })
            {
                var s = new Settings { RecordKey = record, PlayKey = play, PlayKey2 = new Hotkey(0, Keys.F7), TwoSlots = two };
                string problem = KeysPage.Problem(s, two, 2, new Hotkey(play.Modifiers, (Keys)play.Key), free);
                if (!two) Assert(problem == null, "com uma vaga, a tecla da 2ª vaga igual à de Rodar foi recusada: " + problem);
                else Assert(problem != null && problem.IndexOf("mesma tecla", StringComparison.Ordinal) >= 0,
                    "com duas vagas, teclas iguais foram aceitas");
                string same = KeysPage.Problem(s, two, 1, new Hotkey(record.Modifiers, (Keys)record.Key), free);
                Assert(same != null && same.IndexOf("mesma tecla", StringComparison.Ordinal) >= 0, "Gravar e Rodar iguais foram aceitas");
                Assert(KeysPage.Problem(s, two, 0, new Hotkey(), free) != null, "a tecla de emergência ficou vazia");
            }

            // A key another program holds is refused, through the window's own trial.
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                using (var other = new QuietForm())
                {
                    var handle = form.Handle;
                    var held = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F9);
                    Assert(Native.RegisterHotKey(other.Handle, 0x7F77, held.Modifiers | Native.MOD_NOREPEAT, (uint)held.Key),
                        "não consegui reservar a tecla de teste");
                    try
                    {
                        var host = (IPageHost)form;
                        Assert(!host.CanRegister(held), "a sonda não vê a tecla reservada por outro programa");
                        Assert(host.CanRegister(record), "a sonda recusou uma tecla livre");
                        var s = new Settings { RecordKey = record, PlayKey = play, PlayKey2 = new Hotkey(0, Keys.F7), TwoSlots = false };
                        string problem = KeysPage.Problem(s, false, 1, held, host.CanRegister);
                        Assert(problem != null && problem.IndexOf("reservada pelo Windows ou por outro programa", StringComparison.Ordinal) >= 0,
                            "tecla já reservada por outro programa foi aceita");
                    }
                    finally { Native.UnregisterHotKey(other.Handle, 0x7F77); }
                }
            }
            finally { ResetFormState(); }
        }

        // Jitter is a few pixels of variation around a valid step. Near the
        // window edge it used to leave the window and end the run.
        private static void TestJitterStaysInside()
        {
            var area = new Rectangle(100, 100, 800, 600);
            Equal(new Point(100, 350), DesktopInput.ClampJitter(area, new Point(102, 350), new Point(96, 350)),
                "variação para fora pela esquerda não foi puxada de volta");
            Equal(new Point(899, 699), DesktopInput.ClampJitter(area, new Point(897, 697), new Point(903, 703)),
                "variação para fora pelo canto não foi puxada de volta");
            Equal(new Point(400, 300), DesktopInput.ClampJitter(area, new Point(398, 302), new Point(400, 300)),
                "variação dentro da área foi alterada");
            Equal(new Point(50, 50), DesktopInput.ClampJitter(area, new Point(50, 50), new Point(55, 55)),
                "ponto-base inválido foi transformado em ponto válido");
            var mapped = new WindowMappedInput(new DesktopInput(), area, area);
            Equal(new Point(100, 350), mapped.KeepJitterInside(new Point(102, 350), new Point(96, 350)),
                "macro relativo à janela deixou a variação sair da área gravada");
        }

        // Pointer over another window for a moment: that click is skipped and
        // the auto-clicker goes on (it used to stop on the first such click).
        private static void TestAutoClickSkipsBlockedClick()
        {
            var input = new FakeClicker { BlockFirst = 3 };
            var player = new Player();
            var macro = Macro.NewAutoClick();
            macro.IntervalMs = 10;
            var s = PlayerSettings(false);
            player.Start(macro, s, input, null, null, "", 0);
            Assert(WaitUntil(delegate { return player.CyclesDone >= 5; }, 4000),
                "autoclique parou depois de um clique fora do jogo (cliques=" + player.CyclesDone + ", tentativas=" + input.Calls + ")");
            Assert(player.StopAndWait(1500), "autoclique não parou quando pedido");
        }

        // A travel leg that cannot be drawn (cursor over another window, a
        // point that cannot be mapped) is skipped; the steps still run.
        private static void TestTravelFailureIsNotFatal()
        {
            var input = new FakeTraveler();
            var player = new Player();
            var macro = new Macro { Target = "desktop", LoopMode = "infinite", Speed = 10 };
            for (int i = 0; i < 3; i++)
                macro.Steps.Add(new Step { X = 100 + i * 10, Y = 100, X2 = 100 + i * 10, Y2 = 100, DelayAfterMs = 60,
                                           Path = new List<int> { 90 + i * 10, 95, 10, 100 + i * 10, 100, 40 } });
            var s = PlayerSettings(false);
            s.FollowPath = true;
            player.Start(macro, s, input, null, null, "", 0);
            Assert(WaitUntil(delegate { return player.CyclesDone >= 2; }, 5000),
                "o macro terminou porque um deslocamento falhou (ciclos=" + player.CyclesDone + ", toques=" + input.Taps + ")");
            Assert(input.Moves > 0, "o teste não exerceu nenhum deslocamento");
            Assert(player.StopAndWait(1500), "macro não parou quando pedido");
        }

        private static void TestDesktopTakeIsKept()
        {
            Equal("", MainForm.IgnoredClicksNote(0, "Roblox"), "gravação sem cliques fora ganhou aviso");
            Equal("1 clique fora da área do Roblox foi ignorado.", MainForm.IgnoredClicksNote(1, "Roblox"), "aviso de 1 clique");
            Equal("3 cliques fora da área do Roblox foram ignorados.", MainForm.IgnoredClicksNote(3, "Roblox"), "aviso de 3 cliques");
            // The real flow: a desktop take fed into the app's own recorder
            // (no mouse is moved), then the app's own StopRecording.
            // One click on another program among clicks on the game: that
            // click goes, its time stays in the pause, the binding stays.
            RecordFakeDesktopTake(new[] { 1001u, 1002u, 1001u }, null, null, 2,
                "1 clique fora da área do Jogo de teste foi ignorado", "jogo1.exe", "screen", 1540, null);
            // A drag pressed on the game and released over another program.
            RecordFakeDesktopTake(new[] { 1001u, 1001u, 1001u }, new[] { 0u, 1002u, 0u }, null, 2,
                "1 clique fora da área do Jogo de teste foi ignorado", "jogo1.exe", "screen", 1540, null);
            // Split between two programs: tied to the one with more clicks
            // (a tie goes to the first), the other one's clicks left out and
            // the program named, so a wrong choice shows at once.
            RecordFakeDesktopTake(new[] { 1001u, 1002u }, null, null, 1,
                "1 clique fora da área do Jogo de teste foi ignorado", "jogo1.exe", "screen", -1, null);
            // The window moved 100 px between the two clicks: both end up in
            // the same game pixels, relative to the window (x 500 in the old
            // place is x 600 in the new one), and nothing is left out.
            var before = new Rectangle(400, 300, 800, 600);
            var after = new Rectangle(500, 300, 800, 600);
            RecordFakeDesktopTake(new[] { 1001u, 1001u }, null, new[] { before, after }, 2,
                "salvo na Biblioteca", "jogo1.exe", "client", -1, new[] { 600, 560 });
            // Mostly on the desktop with one click on some program (a
            // notification, the Start menu): kept whole and unbound, as
            // before, not tied to that program with the rest thrown out.
            RecordFakeDesktopTake(new[] { 1003u, 1003u, 1003u, 1002u }, null, null, 4,
                "salvo na Biblioteca", "", "screen", -1, null);
            // Every click off the game's area: nothing saved, and the line says why.
            RecordFakeDesktopTake(new[] { 1001u }, null, new[] { before }, 0,
                "O clique caiu fora da área do Jogo de teste", "", "", -1, null, new[] { 290 });
            // A press above the drawable area of the same, unmoved window (the
            // title bar: dragging the window itself) is not a game click.
            RecordFakeDesktopTake(new[] { 1001u, 1001u, 1001u }, null, new[] { before, before, before }, 2,
                "1 clique fora da área do Jogo de teste foi ignorado", "jogo1.exe", "client", -1, new[] { 500, 620 },
                new[] { 400, 290, 400 });
        }

        // Capture i is pressed at (500 + 60 i, 400), 100 + 800 i ms, on
        // program pids[i] (1001 is the game, jogo1.exe; 1002 another one) and
        // released 60 ms later, over releasePids[i] when given (0: no program
        // noted). clients[i], when given, is the game's drawable area at that
        // press.
        private static void RecordFakeDesktopTake(uint[] pids, uint[] releasePids, Rectangle[] clients, int expectSteps,
                                                  string expectNote, string expectProcess, string expectMode,
                                                  int expectFirstDelay, int[] expectXs)
        {
            RecordFakeDesktopTake(pids, releasePids, clients, expectSteps, expectNote, expectProcess, expectMode,
                                  expectFirstDelay, expectXs, null);
        }

        // ys[i], when given, replaces the press height 400 of capture i.
        private static void RecordFakeDesktopTake(uint[] pids, uint[] releasePids, Rectangle[] clients, int expectSteps,
                                                  string expectNote, string expectProcess, string expectMode,
                                                  int expectFirstDelay, int[] expectXs, int[] ys)
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var seed = StepsMacro("Tomada PC", "desktop");
            var seedPath = MacroLibrary.Save(seed, "tomada-pc");
            try
            {
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, seedPath);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    InvokeForm(form, "StartRecording", new Type[0]);
                    Assert(FormField<bool>(form, "_recording"), "a gravação do PC não começou");

                    var recorder = typeof(MainForm).GetField("_recorder", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    var rt = recorder.GetType();
                    var captureType = rt.GetNestedType("Capture", BindingFlags.NonPublic);
                    var captures = (IList)rt.GetField("_captures", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder);
                    var counts = new Dictionary<uint, int>();
                    for (int i = 0; i < pids.Length; i++)
                    {
                        int y = ys == null ? 400 : ys[i];
                        var capture = NewCapture(captureType, 500 + 60 * i, y, 500 + 60 * i, y, 100 + 800 * i, 160 + 800 * i);
                        SetField(captureType, capture, "Pid", pids[i]);
                        uint release = releasePids == null ? 0u : releasePids[i];
                        SetField(captureType, capture, "ReleasePid", release);
                        if (clients != null)
                        {
                            SetField(captureType, capture, "Client", clients[i]);
                            SetField(captureType, capture, "HasClient", true);
                        }
                        captures.Add(capture);
                        foreach (var pid in new[] { pids[i], release })
                        {
                            if (pid == 0) continue;
                            int n;
                            counts.TryGetValue(pid, out n);
                            counts[pid] = n + 1;
                        }
                    }
                    // What Tally would have noted for those presses and releases:
                    // 1001 the game, 1002 another program, 1003 the desktop.
                    var exes = new Dictionary<uint, string>
                    {
                        { 1001u, @"C:\Jogos\jogo1.exe" }, { 1002u, @"C:\Outros\outro.exe" }, { 1003u, @"C:\Windows\explorer.exe" }
                    };
                    var apps = (IDictionary)rt.GetField("_apps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder);
                    foreach (var pair in counts) apps[pair.Key] = FakeTally(rt, exes[pair.Key], pair.Value);

                    InvokeForm(form, "StopRecording", new Type[0]);
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var macro = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
                    var info = FormField<TextLabel>(form, "lblInfo").Text;
                    if (expectSteps == 0)
                    {
                        // Nothing to save: the slot keeps what it had, and the
                        // line says where the clicks went.
                        Equal("Nada gravado", FormField<TextLabel>(form, "lblStatus").Text, "gravação sem nenhum clique aproveitado");
                        Assert(info.IndexOf(expectNote, StringComparison.Ordinal) >= 0, "o aviso \"" + expectNote + "\" não apareceu: " + info);
                        return;
                    }
                    Assert(macro.Steps.Count == expectSteps, "gravação com passos errados (" + expectNote + "): passos=" + macro.Steps.Count + " · " + info);
                    Assert(info.IndexOf(expectNote, StringComparison.Ordinal) >= 0, "o aviso \"" + expectNote + "\" não apareceu: " + info);
                    Equal(expectProcess, macro.AppProcess ?? "", "vínculo errado para " + expectNote);
                    Equal(expectMode, macro.CoordinateMode, "coordenadas da tomada \"" + expectNote + "\"");
                    if (expectFirstDelay >= 0)
                        Equal(expectFirstDelay, macro.Steps[0].DelayAfterMs, "o tempo do clique descartado não ficou na pausa");
                    if (expectXs != null)
                        for (int i = 0; i < expectXs.Length; i++)
                            Equal(expectXs[i], macro.Steps[i].X, "passo " + (i + 1) + " fora do lugar do jogo");
                    var onDisk = Macro.Load(seedPath);
                    Assert(onDisk != null && onDisk.Steps.Count == expectSteps, "a gravação não foi salva no disco (" + expectNote + ")");
                }
            }
            finally { ResetFormState(); }
        }

        private static object FakeTally(Type recorderType, string exe, int clicks)
        {
            var tallyType = recorderType.GetNestedType("AppTally", BindingFlags.NonPublic);
            var rootType = recorderType.GetNestedType("RootTally", BindingFlags.NonPublic);
            var tally = Activator.CreateInstance(tallyType, true);
            SetField(tallyType, tally, "Exe", exe);
            SetField(tallyType, tally, "Clicks", clicks);
            var root = Activator.CreateInstance(rootType, true);
            SetField(rootType, root, "Clicks", clicks);
            SetField(rootType, root, "Title", "Jogo de teste");
            var roots = (IDictionary)tallyType.GetField("Roots").GetValue(tally);
            roots[IntPtr.Zero] = root;
            return tally;
        }

        // One slot running must not freeze the controls of the other one.
        private static void TestOtherSlotEditableWhileRunning()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    var slots = FormField<Array>(form, "_slots");
                    var first = slots.GetValue(0);
                    var runningField = first.GetType().GetField("Running");
                    runningField.SetValue(first, true);   // state only: no player, no input
                    try
                    {
                        InvokeForm(form, "AddSecondSlot", new Type[0]);
                        Assert((bool)slots.GetValue(1).GetType().GetField("Used").GetValue(slots.GetValue(1)),
                            "a 2ª vaga não abriu com a 1ª rodando");
                        InvokeForm(form, "UpdateRunControls", new Type[0]);
                        var seg = FormField<Control>(form, "segWhere");
                        var swap = FormField<Control>(form, "btnSwap");
                        Assert(seg.Enabled && swap.Enabled, "controles da 2ª vaga travados com a 1ª rodando");
                        InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                        InvokeForm(form, "UpdateRunControls", new Type[0]);
                        Assert(!seg.Enabled && !swap.Enabled, "controles da vaga que roda ficaram liberados");
                    }
                    finally { runningField.SetValue(first, false); }
                }
            }
            finally { ResetFormState(); }
        }

        // With two slots every control of the Macro card (Passos, Gravar de
        // novo, Modo, Velocidade, Até quando) acts on the SELECTED slot, and
        // the selection also follows the key that starts a macro. The card
        // said nothing about which slot that was, and the steps dialog opened
        // with the same title for either macro: editing or re-recording the
        // other one was invisible. Every one of these strings must name it.
        private static void TestTwoSlotsNameTheirMacro()
        {
            // The pure parts first: mode name and dialog title.
            Equal("Emulador", MainForm.ModeLabel(new Macro { Target = "emulator" }), "modo do macro do emulador");
            Equal("Tela do PC", MainForm.ModeLabel(new Macro { Target = "desktop" }), "modo do macro da tela");
            Equal("Autoclique", MainForm.ModeLabel(Macro.NewAutoClick()), "modo do autoclique");
            Equal("lado 2 · caçada · Tela do PC", MainForm.EditorTitleFor("caçada", "Tela do PC", 1, true), "título com duas vagas");
            Equal("caçada · Emulador", MainForm.EditorTitleFor("caçada", "Emulador", 0, false), "título com uma vaga");

            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var slots = FormField<Array>(form, "_slots");
                    var slot0 = slots.GetValue(0);
                    var slot1 = slots.GetValue(1);
                    var macroField = slot0.GetType().GetField("Macro");
                    var pathField = slot0.GetType().GetField("Path");
                    // 3.0: the card of the selected automation always says whose
                    // it is: the name, and the mode first on the line under it;
                    // 3.6: "Lado N" over the name only when there are two.
                    var cap = FormField<TextLabel>(form, "lblSelCap");
                    var title = FormField<TextLabel>(form, "lblTitle");
                    var sub = FormField<SubLine>(form, "lblSub");
                    Func<string> who = delegate { return cap.Text + " | " + title.Text + " | " + sub.FullText; };

                    var emu = new Macro { Name = "macro do emulador", Target = "emulator", Resolution = "1280x720" };
                    emu.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10 });
                    macroField.SetValue(slot0, emu);
                    pathField.SetValue(slot0, Path.Combine(MacroLibrary.Dir, "macro do emulador.json"));
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    Assert(cap.Text == "" && title.Text == "macro do emulador" && sub.FullText.StartsWith("Emulador", StringComparison.Ordinal),
                        "com uma vaga o cartão não disse o macro e onde ele roda: \"" + who() + "\"");

                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    var pc = new Macro { Name = "macro da tela", Target = "desktop", Resolution = "1366x768" };
                    pc.Steps.Add(new Step { X = 20, Y = 20, X2 = 20, Y2 = 20 });
                    macroField.SetValue(slot1, pc);
                    pathField.SetValue(slot1, Path.Combine(MacroLibrary.Dir, "macro da tela.json"));
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    foreach (var part in new[] { "Lado 2", "macro da tela", "Tela do PC" })
                        Assert(who().IndexOf(part, StringComparison.Ordinal) >= 0,
                            "o cartão não disse \"" + part + "\": \"" + who() + "\"");

                    // The selection is what the buttons act on: it must follow.
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    foreach (var part in new[] { "Lado 1", "macro do emulador", "Emulador" })
                        Assert(who().IndexOf(part, StringComparison.Ordinal) >= 0,
                            "depois de trocar de vaga o cartão não disse \"" + part + "\": \"" + who() + "\"");
                    // So does the drawer, which also acts on the selected slot.
                    StringContains(FormField<TextLabel>(form, "lblDrTop").Text, "Lado 1 · macro do emulador", "a gaveta não disse de qual vaga é");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }

            // And the steps dialog carries the same name in its title bar.
            using (var overlay = new OverlayForm())
            {
                var macro = new Macro { Target = "desktop", Resolution = "800x600" };
                macro.Steps.Add(new Step { X = 150, Y = 150, X2 = 150, Y2 = 150 });
                using (var editor = NewEditor(macro, overlay, delegate { return null; }))
                {
                    Equal("Passos do macro", editor.Bar.Title, "título sem macro nomeado");
                    editor.MacroLabel = "lado 2 · macro da tela · Tela do PC";
                    Equal("Passos · lado 2 · macro da tela · Tela do PC", editor.Bar.Title, "título do editor");
                    Equal(editor.Bar.Title, editor.Text, "barra de tarefas do editor");
                    editor.Close();
                }
            }
        }

        // An old recording (no CoordinateMode, or "screen") clicks fixed screen
        // pixels: it starts, and runs while those pixels are inside the window,
        // hitting whatever moved there. The app has to say so.
        private static void TestFixedPositionsAreAnnounced()
        {
            var legacy = new Macro { Target = "desktop", AppProcess = "roblox.exe", AppName = "Roblox" };
            legacy.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100 });
            Assert(MainForm.UsesFixedPositions(legacy), "macro antigo de posições fixas não foi reconhecido");
            legacy.CoordinateMode = "screen";
            Assert(MainForm.UsesFixedPositions(legacy), "\"screen\" é posição fixa");
            foreach (var mode in new[] { "window", "client" })
            {
                var relative = new Macro { Target = "desktop", CoordinateMode = mode, AppProcess = "roblox.exe" };
                relative.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10 });
                Assert(!MainForm.UsesFixedPositions(relative), mode + ": macro relativo virou posição fixa");
            }
            var emulator = new Macro { Target = "emulator" };
            emulator.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10 });
            Assert(!MainForm.UsesFixedPositions(emulator), "macro do emulador não usa posições de tela");
            Assert(!MainForm.UsesFixedPositions(Macro.NewAutoClick()), "autoclique não tem passos de posição fixa");

            // The editor's size refusal says both sizes: "go back to the size
            // of the recording" was an instruction only the app could follow.
            var why = MainForm.EditorOtherSizeReason(new Size(800, 599), new Size(1366, 705));
            foreach (var part in new[] { "800×599", "1366×705" })
                Assert(why.IndexOf(part, StringComparison.Ordinal) >= 0, "a recusa não disse " + part + ": " + why);
        }

        // The app knows the shape a macro was recorded with, so it offers to
        // give it back to the game's window instead of asking for a size
        // nobody can know. The arithmetic first: largest client area with the
        // recorded shape that still fits the work area, chrome included.
        private static void TestWindowFitPlan()
        {
            Rectangle wanted;
            // The real case: recorded 814x696 on a 1366x728 work area, with a
            // 16x39 frame around the client area.
            var chrome = new Size(16, 39);
            Assert(WindowGeometry.TryFitRecordedShape(new Size(814, 696), chrome, new Rectangle(0, 0, 1366, 728), out wanted),
                "não achou uma janela com a forma gravada que coubesse");
            var client = new Size(wanted.Width - chrome.Width, wanted.Height - chrome.Height);
            Assert(WindowGeometry.HasCompatibleAspectRatio(new Rectangle(0, 0, 814, 696), new Rectangle(Point.Empty, client)),
                "a janela planejada não tem a forma da gravação: " + client.Width + "x" + client.Height);
            Assert(wanted.Width <= 1366 && wanted.Height <= 728,
                "a janela planejada não cabe na área de trabalho: " + wanted);
            Assert(client.Height == 728 - chrome.Height,
                "devia usar toda a altura disponível: " + client.Height);
            Assert(wanted.Left >= 0 && wanted.Top >= 0, "a janela planejada saiu da área de trabalho: " + wanted);
            // And the plan must map: that is the whole point of the offer.
            Assert(WindowGeometry.CanMap(WindowGeometry.Classify(new Rectangle(1, 31, 814, 696),
                                                                 new Rectangle(wanted.Left, wanted.Top, client.Width, client.Height))),
                "a janela planejada continuaria recusada pelo próprio app");

            // A work area with no room for the frame, and a degenerate shape.
            Assert(!WindowGeometry.TryFitRecordedShape(new Size(814, 696), new Size(16, 39), new Rectangle(0, 0, 100, 60), out wanted),
                "aceitou uma tela em que a janela não cabe");
            Assert(!WindowGeometry.TryFitRecordedShape(new Size(0, 696), chrome, new Rectangle(0, 0, 1366, 728), out wanted),
                "aceitou uma gravação sem largura");
            // A very wide shape uses the width and keeps the ratio.
            Assert(WindowGeometry.TryFitRecordedShape(new Size(1920, 1080), chrome, new Rectangle(0, 0, 1366, 728), out wanted),
                "não coube uma forma 16:9");
            client = new Size(wanted.Width - chrome.Width, wanted.Height - chrome.Height);
            Assert(WindowGeometry.HasCompatibleAspectRatio(new Rectangle(0, 0, 1920, 1080), new Rectangle(Point.Empty, client)),
                "16:9 planejado fora de proporção: " + client.Width + "x" + client.Height);
        }

        // The same, against a real window that is maximized: it has to be
        // restored, resized, and end up in a shape the app accepts.
        private static void TestWindowFitOnRealWindow()
        {
            var recorded = new Rectangle(0, 0, 400, 300);   // 4:3
            using (var target = Quiet<Form>(delegate { return new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(60, 60, 900, 420) }; }))
            {
                target.Show();
                target.WindowState = FormWindowState.Maximized;
                PumpFor(300);
                Assert(Native.IsZoomed(target.Handle), "a janela de teste não maximizou");
                var fit = typeof(MainForm).GetMethod("FitWindowToShape", BindingFlags.Static | BindingFlags.NonPublic);
                Assert(fit != null, "FitWindowToShape sumiu");
                var why = (string)fit.Invoke(null, new object[] { target.Handle, "client", recorded });
                Assert(why == null, "não ajustou a janela: " + why);
                Assert(!Native.IsZoomed(target.Handle), "a janela continuou maximizada");
                WindowGeometrySnapshot after;
                Assert(WindowGeometry.TryCapture(target.Handle, out after), "não consegui medir a janela ajustada");
                Assert(WindowGeometry.CanMap(WindowGeometry.Classify(recorded, after.ClientBounds)),
                    "a janela ajustada continuaria recusada: " + after.ClientBounds.Width + "x" + after.ClientBounds.Height);
                target.Close();
            }

            // A game that imposes its own size: the app must not claim it
            // worked. This is the boundary the final check exists for.
            using (var stubborn = Quiet<Form>(delegate
            {
                return new QuietForm
                {
                    ShowInTaskbar = false,
                    Opacity = 0,
                    StartPosition = FormStartPosition.Manual,
                    Bounds = new Rectangle(80, 80, 900, 420),
                    MinimumSize = new Size(900, 420),
                    MaximumSize = new Size(900, 420)
                };
            }))
            {
                stubborn.Show();
                PumpFor(200);
                var fit = typeof(MainForm).GetMethod("FitWindowToShape", BindingFlags.Static | BindingFlags.NonPublic);
                var why = (string)fit.Invoke(null, new object[] { stubborn.Handle, "client", recorded });
                Assert(why != null, "a janela manteve o próprio tamanho e o app disse que tinha ajustado");
                Assert(why.IndexOf("forma", StringComparison.Ordinal) >= 0 || why.IndexOf("cabe", StringComparison.Ordinal) >= 0,
                    "o motivo não explica o que houve: " + why);
                stubborn.Close();
            }
        }

        // A refusal of Rodar has to be readable where the person is looking:
        // the main window is hidden behind the strip while macros run, and the
        // strip used to show only the macro's name, so the key and the play
        // button looked dead.
        private static void TestRefusalReachesTheStrip()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var slots = FormField<Array>(form, "_slots");
                    var slot0 = slots.GetValue(0);
                    var slot1 = slots.GetValue(1);
                    var macroField = slot0.GetType().GetField("Macro");
                    var refused = slot0.GetType().GetField("RefusedWhy");

                    var emu = new Macro { Name = "no emulador", Target = "emulator", Resolution = "1280x720" };
                    emu.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10 });
                    macroField.SetValue(slot0, emu);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    // Bound to a program that is not running: a refusal with a
                    // reason, on the slot that was asked to run.
                    var pc = new Macro { Name = "na tela", Target = "desktop", CoordinateMode = "client",
                                         AppProcess = "programa-que-nao-existe.exe", AppName = "Jogo Fechado",
                                         WindowLeft = 0, WindowTop = 0, WindowWidth = 800, WindowHeight = 600 };
                    pc.Steps.Add(new Step { X = 20, Y = 20, X2 = 20, Y2 = 20 });
                    macroField.SetValue(slot1, pc);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 1);

                    var why = (string)refused.GetValue(slot1);
                    Assert(!string.IsNullOrEmpty(why), "a recusa não ficou registrada na vaga");
                    Assert(why.IndexOf("Jogo Fechado", StringComparison.Ordinal) >= 0, "a recusa não nomeia o jogo: " + why);
                    Assert(string.IsNullOrEmpty((string)refused.GetValue(slot0)), "a recusa sujou a outra vaga");

                    // The strip, which is what is on screen while macros run:
                    // its row keeps the macro's name, and the line under the
                    // rows says the refusal, whole, and whose it is.
                    SetField(typeof(MainForm), form, "_compact", true);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    var row2 = FormField<TextLabel>(form, "lblCompact2Main");
                    var line2 = FormField<FlowStripLine>(form, "flowLine2");
                    Assert(OwnVisibleState(line2) && line2.Value.Bold == why && line2.SlotNumber == 2 && line2.CutReport() == null,
                        "a pílula não mostrou a recusa: \"" + line2.Value + "\"");
                    Assert(row2.Text.IndexOf("na tela", StringComparison.Ordinal) >= 0,
                        "com a recusa, a pílula deixou de dizer o nome do macro: \"" + row2.Text + "\"");

                    // And it stops being shown once the macro does start.
                    refused.SetValue(slot1, "");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    Assert(!OwnVisibleState(line2) && row2.Text.IndexOf("na tela", StringComparison.Ordinal) >= 0,
                        "sem recusa, a pílula devia ficar só com o nome do macro: \"" + row2.Text + "\" · \"" + line2.Value + "\"");
                    SetField(typeof(MainForm), form, "_compact", false);
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static void TestKeyHintsAtStartup()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var record = FormField<IconButton>(form, "btnRecord");
                    var play = FormField<IconButton>(form, "btnPlay");
                    Assert(!string.IsNullOrEmpty(record.Hint) && !string.IsNullOrEmpty(play.Hint),
                        "Gravar/Rodar abriram sem o nome das teclas (\"" + record.Hint + "\", \"" + play.Hint + "\")");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private sealed class FakeClicker : IMacroInput, IDesktopMacroInput
        {
            public int BlockFirst;
            private int _calls;
            private bool _blocked;
            public int Calls { get { return Interlocked.CompareExchange(ref _calls, 0, 0); } }
            public bool ClickHere(bool rightButton, Func<bool> cancelled)
            {
                int n = Interlocked.Increment(ref _calls);
                _blocked = n <= BlockFirst;
                return !_blocked;
            }
            public bool TargetBlocked { get { return _blocked; } }
            public Point KeepJitterInside(Point basePoint, Point jittered) { return jittered; }
            public bool PointerSafe { get { return true; } }
            public bool Tap(int x, int y, Func<bool> cancelled) { return true; }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return true; }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return true; }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public void Cancel() { }
        }

        // Every message composed in code must show whole where it is drawn:
        // one line of the status font, two lines of the info text, one line
        // of the small chip. A cut instruction explains nothing.
        private static void TestMessagesFit()
        {
            // 3.0 card: the headline beside its dot, across the card when it
            // is long (the chip gives way), and two lines of explanation under
            // it. The chip has at most 190 px, 156 of them for its text.
            var headline = new Size(328, 22);
            var info = new Size(328, 36);
            var chip = new Size(156, 20);
            Action<string, string> head = delegate(string text, string what)
            { Assert(Draw.FitsBox(text, Fonts.StatusLine, headline, false), what + " não cabe no título: " + text); };
            Action<string, string> body = delegate(string text, string what)
            { Assert(Draw.FitsBox(text, Fonts.Info, info, true), what + " não cabe em duas linhas: " + text); };

            foreach (var p in Adb.Problems)
            {
                head(p[0], "problema do ADB");
                Assert(Draw.FitsBox(p[0], Fonts.Small, chip, false), "problema do ADB não cabe no chip: " + p[0]);
                head(p[1], "pausa do emulador");
                body(p[2], "explicação do ADB");
            }
            head("Pausado: emulador não responde", "pausa do emulador");

            string detail;
            head(Player.DescribeDesktopFailure(true, 999, out detail), "parada do PC");
            body(detail, "detalhe da parada do PC");
            head(Player.DescribeDesktopFailure(false, 999, out detail), "erro do mouse");
            body(detail, "detalhe do erro do mouse");

            var ellipsize = typeof(MainForm).GetMethod("Ellipsize", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(ellipsize != null, "MainForm.Ellipsize sumiu");
            var longName = (string)ellipsize.Invoke(null, new object[] { "Macro de farm noturno do mapa grande", Fonts.Body, 160 });
            var longApp = (string)ellipsize.Invoke(null, new object[] { "Genshin Impact Cloud Edition", Fonts.Body, 110 });
            foreach (int ignored in new[] { 1, 12 })
            {
                string note = MainForm.IgnoredClicksNote(ignored, longApp);
                body(MainForm.SavedTakeInfo(longName, "999 passos", false, note), "gravação salva com cliques ignorados");
                body(MainForm.SavedTakeInfo(longName, "999 passos", true, note), "gravação salva como nova com cliques ignorados");
                body(MainForm.AllClicksIgnoredInfo(ignored, longApp), "gravação com todos os cliques fora");
            }
            body(MainForm.SavedTakeInfo(longName, "999 passos", true, ""), "gravação salva como nova");
            body(MainForm.SavedTakeInfo(longName, "999 passos", false, ""), "gravação salva");
            head("Passo fora da tela", "recusa do emulador");
            body("O passo 999 fica fora da tela do emulador (1920x1080). Corrija em Editar passos ou grave de novo.", "passo fora da tela do emulador");
            body(MainForm.FixedPointsOutsideInfo, "macro de posições fixas fora da janela");
            head("Posições fixas", "macro antigo carregado");
            body(MainForm.FixedPositionsInfo, "macro antigo de posições fixas");
            body("Primeira volta · 00:00 · posições fixas: janela como na gravação", "posições fixas enquanto roda");
            head(MainForm.TargetGoneReason, "parada com a janela fechada");
            body(MainForm.TargetGoneInfo, "explicação da janela fechada");
            // The editor's hint line: two lines of the small font, 436 px.
            var hint = new Size(436, 32);
            foreach (bool running in new[] { true, false })
                Assert(Draw.FitsBox(MainForm.EditorOfflineReason(running), Fonts.Small, hint, true),
                    "motivo do editor sem o jogo não cabe: " + MainForm.EditorOfflineReason(running));
            // Mostrar and Editar na tela leave their refusal in the same line.
            // The size refusal carries two sizes; measure it with the widest
            // ones the number fields allow (four digits each).
            foreach (var why in new[] { MainForm.EditorOtherSizeReason(new Size(3840, 2160), new Size(1280, 1024)),
                                        MainForm.EditorStepOutsideRecordedReason, MainForm.EditorMovedReason,
                                        EditorForm.GameGoneReason(true), EditorForm.GameGoneReason(false),
                                        EditorForm.MinimizedReason(true), EditorForm.MinimizedReason(false),
                                        EditorForm.ResolutionChangedReason("3840x2160", "1920x1080") })
                Assert(Draw.FitsBox(why, Fonts.Small, hint, true), "motivo de não mostrar os pontos não cabe: " + why);
            Assert(Draw.FitsBox("O passo 999 ficou fora da janela do jogo. Ajuste X e Y antes de salvar.", Fonts.Small, hint, true),
                "aviso do Salvar do editor não cabe");
            body(MainForm.AdbMissingInfo + " Ou troque para Tela do PC.", "BlueStacks não encontrado ao gravar");
            head("Pontos fora da janela", "recusa de posições fixas");
            head("Pausado: mouse fora da janela", "pausa do autoclique sem vínculo");
            head("Pausado: mouse fora do Roblox", "pausa do autoclique");
        }

        // An unbound auto-clicker paused because the pointer left its window
        // said "the game left the front" while the game was in front. The
        // rule runs here on real windows of this test, with the pointer and
        // the foreground answered by the test.
        private static void TestUnboundPauseReason()
        {
            const uint notOwn = 0xFFFFFFF0u;   // these windows are the test's; they stand for the game
            using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0 })
            using (var other = new QuietForm { ShowInTaskbar = false, Opacity = 0 })
            {
                IntPtr gameWindow = game.Handle, otherWindow = other.Handle;
                IntPtr front = gameWindow;
                bool pointerInside = false;
                string why = null;
                IntPtr adopted = IntPtr.Zero;
                int gone = 0;
                var health = MainForm.UnboundHealth(notOwn, gameWindow, true,
                    delegate { return front; }, delegate(IntPtr w) { return pointerInside; },
                    delegate(IntPtr w) { adopted = w; }, delegate(string s) { why = s; }, delegate { gone++; });
                Assert(!health(), "autoclique sem vínculo seguiu com o mouse fora da janela");
                Equal("Pausado: mouse fora da janela", why, "motivo da pausa com o mouse fora");
                pointerInside = true;
                Assert(health(), "autoclique sem vínculo não voltou com o mouse na janela");
                Equal("", why, "o motivo ficou depois de o mouse voltar");
                front = otherWindow;
                Assert(!health(), "outra janela na frente não pausou");
                Equal("", why, "outra janela na frente ganhou o motivo do mouse");

                Assert(gone == 0, "a janela viva foi dada como fechada");

                // From Rodar there is no target yet: the first window that
                // comes to the front is adopted, and a macro ignores the pointer.
                front = gameWindow;
                var fromButton = MainForm.UnboundHealth(notOwn, IntPtr.Zero, false,
                    delegate { return front; }, delegate(IntPtr w) { return false; },
                    delegate(IntPtr w) { adopted = w; }, delegate(string s) { why = s; }, delegate { gone++; });
                Assert(fromButton() && adopted == gameWindow, "a primeira janela na frente não foi adotada");

                // The target closes: the run ends, and another window of the
                // same program in front is not taken in its place.
                game.Dispose();
                front = otherWindow;
                adopted = IntPtr.Zero;
                Assert(!health() && gone == 1, "com a janela fechada, o macro sem vínculo não parou");
                Assert(adopted == IntPtr.Zero, "outra janela foi adotada no lugar da que fechou");
            }
        }

        // A bound run whose window closed used to move on, by itself, to any
        // window of the same program (a second Roblox played by hand, another
        // game with the same Game.exe). The app's own start path runs here on
        // a window of this test, with a long countdown: nothing is clicked.
        private static void TestBoundRunStopsWhenWindowCloses()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings
            {
                RecordKey = new Hotkey(chord, Keys.F10),
                PlayKey = new Hotkey(chord, Keys.F11),
                PlayKey2 = new Hotkey(chord, Keys.F12),
                CountdownSec = 10,
                Target = "desktop"
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            var auto = Macro.NewAutoClick();
            auto.AppProcess = Path.GetFileName(exe).ToLowerInvariant();
            auto.AppExe = exe;
            auto.AppName = "Jogo de teste";
            var path = MacroLibrary.Save(auto, "autoclique-janela-teste");
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste" })
                using (var form = new MainForm())
                {
                    game.Show();
                    var handle = form.Handle;   // hotkeys: the start refuses without the emergency key
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    // The macro is bound to this test's own program, whose
                    // hidden MainForm can hold the foreground, and the start
                    // takes the window in front. Either the "game" is in
                    // front, or no window of this program is, and the only
                    // visible one (the "game") is found by enumeration.
                    // (A run takes the foreground only when Windows lets it,
                    // after the person has been idle for a while.)
                    game.Activate();
                    Application.DoEvents();
                    var front = Native.GetForegroundWindow();
                    uint me;
                    using (var p = Process.GetCurrentProcess()) me = (uint)p.Id;
                    Assert(front == game.Handle || Native.ProcessIdOfWindow(front) != me,
                        "outra janela deste teste ficou na frente (\"" + Native.TitleOfWindow(front) + "\")");
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var st = slot.GetType();
                    var player = (Player)st.GetField("Player").GetValue(slot);
                    try
                    {
                        Assert((bool)st.GetField("Running").GetValue(slot),
                            "o autoclique vinculado não começou: " + FormField<TextLabel>(form, "lblStatus").Text + " · " +
                            FormField<TextLabel>(form, "lblInfo").Text);
                        Assert(player.Health != null, "o player não expôs a checagem de saúde");
                        var gameWindow = game.Handle;
                        var target = (IntPtr)st.GetField("TargetWindow").GetValue(slot);
                        Equal(gameWindow, target, "o macro não pegou a janela de teste como alvo (pegou \"" +
                            Native.TitleOfWindow(target) + "\", visível=" + Native.IsWindowVisible(target) +
                            ", da frente=" + (Native.GetForegroundWindow() == target) + ")");
                        // Loading another macro into the slot zeroes this field
                        // while the run winds down; the check must not read it.
                        st.GetField("TargetWindow").SetValue(slot, IntPtr.Zero);
                        player.Health();
                        Equal("", (string)st.GetField("StopReason").GetValue(slot),
                            "a checagem leu a janela zerada por outro caminho e deu a janela como fechada");
                        game.Dispose();   // the game window closes during the countdown
                        Assert(!player.Health(), "com a janela fechada, a checagem disse que está tudo bem");
                        Equal(MainForm.TargetGoneReason, (string)st.GetField("StopReason").GetValue(slot),
                            "com a janela fechada, o macro vinculado não parou dizendo o motivo (pausa: \"" +
                            st.GetField("PauseWhy").GetValue(slot) + "\")");
                    }
                    finally { Assert(player.StopAndWait(3000), "o autoclique de teste não parou"); }
                }
            }
            finally { ResetFormState(); }
        }

        // With the button up, a move to a point off the screen goes to the
        // edge so the travel can continue, but that edge point must not become
        // the approved press point: a drag recorded on the part of a window
        // now off the screen was pressed at the screen edge. Only the rule is
        // tested here; the real move would take the user's mouse.
        private static void TestOffScreenTravelIsNotAPressPoint()
        {
            var screen = new Rectangle(0, 0, 1920, 1080);
            Point to;
            Assert(DesktopInput.TravelPoint(screen, 100, 200, out to) && to == new Point(100, 200),
                "ponto na tela deixou de ser o ponto esperado");
            Assert(!DesktopInput.TravelPoint(screen, 2100, 200, out to) && to == new Point(1919, 200),
                "ponto fora da tela foi tratado como ponto de clique na borda");
            Assert(!DesktopInput.TravelPoint(screen, -5, -5, out to) && to == new Point(0, 0),
                "ponto fora pela esquerda/topo foi tratado como ponto de clique");
        }

        // Paused, the strip said "jogo saiu da frente" for every cause, the
        // mouse outside the game and a window settling included.
        private static void TestStripShowsPauseCause()
        {
            Equal("Pausado: mouse fora do Roblox · volte o mouse para dentro", StripWords.Paused("Pausado: mouse fora do Roblox", "Roblox").ToString(), "causa da pausa na faixa");
            Equal("Pausado: o Roblox saiu da frente · volte ao jogo", StripWords.Paused("Pausado: Roblox saiu da frente", "Roblox").ToString(), "o jogo saiu da frente");
            Equal("Pausado", StripWords.Paused("Pausado", "Roblox").ToString(), "pausa sem causa");
            foreach (var p in Adb.Problems) Assert(StripWords.Paused(p[1], "BlueStacks").Rest.Length > 0, "a pausa não diz o que fazer: " + p[1]);
            ResetFormState();
            // A short key, like the default "Pause", beside the cause: that is
            // where it used to vanish. F13–F15 are free on any keyboard.
            var s = new Settings
            {
                RecordKey = new Hotkey(0, Keys.F14),
                PlayKey = new Hotkey(0, Keys.F13),
                PlayKey2 = new Hotkey(0, Keys.F15)
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;   // registers the keys, so the strip draws the play key
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var st = slot.GetType();
                    st.GetField("Running").SetValue(slot, true);   // state only: no player
                    try
                    {
                        st.GetField("State").SetValue(slot, PlayerState.Paused);
                        st.GetField("Status").SetValue(slot, "Pausado: mouse fora do Roblox");
                        typeof(MainForm).GetField("_compact", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, true);
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        var line = FormField<FlowStripLine>(form, "flowLine1");
                        var key = FormField<TextLabel>(form, "lblCompactKey");
                        Assert(OwnVisibleState(key) && key.Text == "F13", "a tecla de rodar não apareceu na faixa: \"" + key.Text + "\"");
                        Assert(OwnVisibleState(line) && line.Value.Bold == "Pausado: mouse fora do Roblox" && line.CutReport() == null,
                            "a causa da pausa sumiu da faixa (" + line.Value + ", visível=" + OwnVisibleState(line) + ")");
                        Assert(line.Top >= key.Bottom, "a causa da pausa passou por baixo da tecla");
                    }
                    finally { st.GetField("Running").SetValue(slot, false); }
                }
            }
            finally { ResetFormState(); }
        }

        private static void TestEditorOffline()
        {
            Assert(MainForm.EditorOfflineReason(false).IndexOf("não está aberto", StringComparison.Ordinal) >= 0,
                "com o jogo fechado, o editor não disse que ele está fechado");
            Assert(MainForm.EditorOfflineReason(true).IndexOf("não está aberto", StringComparison.Ordinal) < 0,
                "com o jogo aberto (minimizado ou duplicado), o editor disse que ele não está aberto");
            var steps = new List<Step>
            {
                new Step { KindValue = StepKind.Tap, X = 500, Y = 400, X2 = 0, Y2 = 0 },   // a tap's X2/Y2 means nothing
                new Step { KindValue = StepKind.Swipe, X = 600, Y = 450, X2 = 700, Y2 = 480 }
            };
            Equal(Rectangle.FromLTRB(500, 400, 701, 481), MainForm.StepsBounds(steps),
                "área dos passos (onde nasce um passo novo sem o jogo)");
            Equal(Rectangle.Empty, MainForm.StepsBounds(new List<Step>()), "área de um macro sem passos");
        }

        // Real-mouse stand-in whose Nth tap lands outside the game.
        private sealed class FakeBlockedAt : IMacroInput, IDesktopMacroInput
        {
            private readonly int _blockAt;
            private int _taps;
            public FakeBlockedAt(int blockAt) { _blockAt = blockAt; }
            public bool TargetBlocked { get; private set; }
            public Point KeepJitterInside(Point basePoint, Point jittered) { return jittered; }
            public bool PointerSafe { get { return true; } }
            public bool Tap(int x, int y, Func<bool> cancelled)
            {
                TargetBlocked = Interlocked.Increment(ref _taps) == _blockAt;
                return !TargetBlocked;
            }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return true; }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return true; }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return true; }
            public void Cancel() { }
        }

        // A stray click kept in a macro stops the run; the stop must say
        // which step, or nobody can find it in Passos.
        private static void TestStopNamesTheStep()
        {
            var input = new FakeBlockedAt(3);
            var player = new Player();
            var macro = new Macro { Target = "desktop", LoopMode = "infinite", Speed = 10 };
            for (int i = 0; i < 4; i++)
                macro.Steps.Add(new Step { X = 100 + i * 10, Y = 100, X2 = 100 + i * 10, Y2 = 100, DelayAfterMs = 50 });
            string finished = null;
            player.Finished += delegate(string reason) { finished = reason; };
            player.Start(macro, PlayerSettings(false), input, null, null, "", 0);
            Assert(WaitUntil(delegate { return finished != null; }, 5000), "o macro não parou no clique fora do jogo");
            Equal("Parado: alvo mudou", finished, "motivo da parada");
            Assert((player.LastDetail ?? "").StartsWith("Passo 3: ", StringComparison.Ordinal),
                "a parada não disse o passo: " + player.LastDetail);
        }

        private sealed class FakeTraveler : IMacroInput
        {
            private int _moves, _taps;
            public int Moves { get { return Interlocked.CompareExchange(ref _moves, 0, 0); } }
            public int Taps { get { return Interlocked.CompareExchange(ref _taps, 0, 0); } }
            public bool Move(int x, int y) { Interlocked.Increment(ref _moves); return false; }   // every travel leg fails
            public bool Tap(int x, int y, Func<bool> cancelled) { Interlocked.Increment(ref _taps); return true; }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return true; }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return true; }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return true; } }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return true; }
            public void Cancel() { }
        }

        // BlueStacks 5 appears in `adb devices` as emulator-5554 only; with an
        // `adb connect` it also appears as 127.0.0.1:5555. Both are the same
        // Android on the port the installation declares.
        private static void TestAdbSerialIdentity()
        {
            var ports = new HashSet<int> { 5555 };
            int port;
            Assert(Adb.LooksLikeLocalEmulator("emulator-5554", "product:NE2211 model:NE2211", ports, true, out port) && port == 5555,
                "emulator-5554 com o BlueStacks aberto na porta 5555 foi recusado");
            Assert(Adb.LooksLikeLocalEmulator("127.0.0.1:5555", "", ports, true, out port) && port == 5555,
                "127.0.0.1:5555 foi recusado");
            Assert(!Adb.LooksLikeLocalEmulator("emulator-5554", "", ports, false, out port),
                "emulator-5554 aceito com o BlueStacks fechado (pode ser outro emulador)");
            Assert(!Adb.LooksLikeLocalEmulator("emulator-5556", "", ports, true, out port),
                "emulator-5556 aceito numa porta que não é do BlueStacks");
            Assert(!Adb.LooksLikeLocalEmulator("R58M123ABC", "usb:1-1 product:x", ports, true, out port),
                "aparelho USB aceito como emulador");
            Assert(!Adb.LooksLikeLocalEmulator("127.0.0.1:5555", "usb:1-1", ports, true, out port),
                "sinal de USB ignorado");
            Assert(Array.IndexOf(Adb.DefaultBlueStacksPorts, 5555) >= 0,
                "sem o arquivo de configuração, a porta padrão 5555 precisa valer");
        }

        // The strip decides where the headline ends from its own state, never
        // from Control.Visible, which answers for the whole ancestry and is
        // false until the window is shown. With a window that was never shown,
        // reading it back put the limit past the key and the stop button.
        private static void TestCompactLimitWithoutShownWindow()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    var slots = FormField<Array>(form, "_slots");
                    var slot0 = slots.GetValue(0);
                    // 3.6: the headline is the macro's name: this one goes past
                    // the strip's widest, where a name ends in "…".
                    slot0.GetType().GetField("Macro").SetValue(slot0, StepsMacro(
                        "Ponteiro saiu da janela, foi coberto ou o mouse foi movido durante a ação, e o nome ainda continua", "desktop"));
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    var main = FormField<Control>(form, "lblCompactMain");
                    Assert(main.Text.EndsWith("…", StringComparison.Ordinal), "o nome coube inteiro: o caso não exerce o limite (\"" + main.Text + "\")");
                    var key = FormField<Control>(form, "lblCompactKey");
                    var stop = FormField<Control>(form, "btnCompactStop");
                    Assert(!form.Visible, "este caso exige a janela ainda não mostrada");
                    Assert(OwnVisibleState(key) && key.Text.Length > 0,
                        "sem a tecla na faixa o caso não exerce o limite (tecla=\"" + key.Text + "\")");
                    Assert(main.Right <= key.Left,
                        "o título passou da tecla com a janela não mostrada: direita=" + main.Right + " tecla=" + key.Left);
                    Assert(main.Right <= stop.Left, "o título alcançou o botão de parar");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                }
            }
            finally { ResetFormState(); }
        }

        // The main window's timers are not components of the form: disposed,
        // it left three of them ticking on a window that no longer existed.
        // One disposed in compact mode, with the cursor over the place it had
        // been, threw from the hover timer every 150 ms (going back to 100%
        // opacity reads the handle of the window): Windows showed its error
        // box for each one. The same window also kept the map it created.
        private static void TestDisposedMainFormStopsTimers()
        {
            ResetFormState();
            try
            {
                var names = new[] { "_hoverTimer", "_watchTimer", "_emuTimer" };
                var timers = new List<System.Windows.Forms.Timer>();
                MainForm gone;
                OverlayForm map;
                // Never shown, so nothing reaches the screen; the compact mode
                // is the real one, and its hover timer runs meanwhile.
                using (var form = new MainForm())
                {
                    gone = form;
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Assert((bool)typeof(MainForm).GetField("_compact", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form),
                        "o modo compacto não ligou: o caso não exerce nada");
                    PumpFor(350);
                    foreach (var n in names)
                    {
                        var t = FormField<System.Windows.Forms.Timer>(form, n);
                        Assert(t.Enabled, n + " não estava ligado: o caso não exerce nada");
                        timers.Add(t);
                    }
                    map = (OverlayForm)typeof(MainForm).GetProperty("Overlay", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
                }
                for (int i = 0; i < names.Length; i++)
                    Assert(!timers[i].Enabled, names[i] + " continuou ligado depois de a janela ser descartada");
                Assert(map.IsDisposed, "o mapa da janela principal continuou vivo depois de ela ser descartada");
                // The place the window remembers now under the cursor (only the
                // numbers of a window that no longer exists move, not the
                // mouse): a hover timer still alive would throw here.
                var at = Cursor.Position;
                gone.Bounds = new Rectangle(at.X - 5, at.Y - 5, 20, 20);
                PumpFor(450);
            }
            finally { ResetFormState(); }
        }

        // Disposed without closing (the tests do it; a crash path could): the
        // players stop sending actions, the recorder lets go of its mouse hook
        // and the ADB refuses to run again.
        private static void TestDisposedMainFormReleasesRuns()
        {
            ResetFormState();
            try
            {
                var input = new CountingInput();
                Player player;
                Recorder recorder;
                Adb adb;
                using (var form = new MainForm())
                {
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    var macro = new Macro { Target = "emulator", LoopMode = "infinite", Speed = 10 };
                    macro.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 20 });
                    player.Start(macro, PlayerSettings(false), input, null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.Taps >= 3; }, 4000),
                        "o player não chegou a rodar: o caso não exerce nada (toques=" + input.Taps + ")");
                    recorder = FormField<Recorder>(form, "_recorder");
                    // Stands for an installed hook; only its release is looked
                    // at (no real hook: the machine's mouse is never touched).
                    SetField(typeof(Recorder), recorder, "_hook", new IntPtr(1));
                    Assert(recorder.IsRecording, "o gancho de faz de conta não entrou: o caso não exerce nada");
                    // An ADB the form owns, whether or not BlueStacks is here.
                    var real = FormField<Adb>(form, "_adb");
                    if (real != null) real.Dispose();
                    adb = UninitializedAdb();
                    SetField(typeof(MainForm), form, "_adb", adb);
                }
                Assert(!player.IsRunning, "um player continuou rodando depois de a janela ser descartada");
                int after = input.Taps;
                Thread.Sleep(300);
                Assert(input.Taps == after, "o player seguiu mandando ações depois de a janela ser descartada (" + after + " → " + input.Taps + ")");
                Assert(!recorder.IsRecording, "o gancho do gravador ficou instalado depois de a janela ser descartada");
                Assert((bool)typeof(Adb).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(adb),
                    "o ADB da janela não foi encerrado junto com ela");
                Assert(!adb.HasDevice(), "o ADB encerrado ainda procurou o dispositivo");
                Assert(adb.Run("echo x", 2000, adb.CancellationGeneration) == null && adb.LastError == "ADB já foi encerrado.",
                    "o ADB encerrado aceitou um comando (erro: " + adb.LastError + ")");
            }
            finally { ResetFormState(); }
        }

        // The guard of this runner: an exception in a WinForms event is kept
        // for the group instead of Windows' error box (which would wait for a
        // click), and it comes back as the group's failure.
        private static void TestGuardKeepsUiExceptions()
        {
            using (var f = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            {
                f.Show();
                f.BeginInvoke((Action)delegate { throw new InvalidOperationException("erro de propósito do teste"); });
                PumpFor(50);
                f.Hide();
            }
            // Only this test's own record is taken back: anything else the
            // group left is still there for Run to report.
            string kept = null;
            lock (_stray)
            {
                int at = _stray.FindIndex(delegate(string s) { return s.Contains("erro de propósito do teste"); });
                if (at >= 0) { kept = _stray[at]; _stray.RemoveAt(at); }
            }
            Assert(kept != null, "a exceção num evento da interface não foi guardada para o grupo");
        }

        internal const string GuardSelfCheckFlag = "--autoteste-guarda";

        // The child run: groups that break the guard's rules on purpose (an
        // exception in an event, a box or a rehearsal result nobody answers,
        // another window left waiting, a window left on the screen). None is
        // part of the normal suite.
        private static int RunGuardViolations()
        {
            try
            {
                Run("proposital: exceção num evento da interface", delegate
                {
                    using (var f = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                    {
                        f.Show();
                        f.BeginInvoke((Action)delegate { throw new InvalidOperationException("exceção proposital da autoverificação"); });
                        PumpFor(50);
                        f.Hide();
                    }
                });
                Run("proposital: caixa sem resposta", delegate
                {
                    var settings = new Settings();
                    using (var box = Quiet<ChoiceForm>(delegate
                    {
                        return new ChoiceForm(Theme.Resolve(settings), settings, "Caixa da autoverificação", "Ninguém responde esta caixa.",
                                              new[] { "Ok" }, new[] { ButtonRole.Accent }, null, null);
                    }))
                    {
                        box.ShowInTaskbar = false;
                        box.StartPosition = FormStartPosition.Manual;
                        box.Location = new Point(-3000, -3000);
                        box.ShowDialog();   // the guard closes it
                    }
                });
                Run("proposital: resultado do ensaio sem resposta", delegate
                {
                    var settings = new Settings();
                    using (var box = Quiet<RehearsalResultForm>(delegate
                    {
                        return new RehearsalResultForm(Theme.Resolve(settings), settings, "Fluxo da autoverificação", "Ninguém responde este resultado.",
                                                       new List<RehearsalRow>(), null);
                    }))
                    {
                        box.StartPosition = FormStartPosition.Manual;
                        box.Location = new Point(-3000, -3000);
                        box.ShowDialog();   // the guard closes it
                    }
                });
                Run("proposital: edição esperando alguém", delegate
                {
                    // Any other window shown to wait (MT_TESTE_JANELA_MS makes
                    // the guard's limit short in this child run).
                    using (var f = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                        f.ShowDialog();   // the guard closes it
                });
                Run("proposital: autoteste da proteção com outro erro no mesmo grupo", delegate
                {
                    // The guard's own test takes back only its own record: this
                    // other error must still fail the group.
                    using (var f = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                    {
                        f.Show();
                        f.BeginInvoke((Action)delegate { throw new InvalidOperationException("outro erro no mesmo grupo"); });
                        PumpFor(50);
                        f.Hide();
                    }
                    TestGuardKeepsUiExceptions();
                });
                Run("proposital: janela visível na tela", delegate
                {
                    // 2x2 pixels at 10% in the corner of the screen: the guard
                    // sees it, a person does not.
                    var screen = SystemInformation.VirtualScreen;
                    using (var f = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Bounds = new Rectangle(screen.Left, screen.Top, 2, 2), Opacity = 0.1 })
                    {
                        f.Show();
                        PumpFor(VisibleWindowMs + 300);
                        f.Hide();
                    }
                });
                return Summary();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FALHOU: " + ex.Message);
                return 1;
            }
        }

        // The guard must make the run end with an error, in the normal, the
        // listing and the continuing modes alike. A child run of this same
        // program breaks each rule on purpose; each run must exit with an
        // error that names what happened.
        private static void TestGuardFailsTheRun()
        {
            string exe = Assembly.GetEntryAssembly().Location;
            Func<string, string, string[]> child = delegate(string filter, string mode)
            {
                var psi = new ProcessStartInfo(exe, GuardSelfCheckFlag + (filter.Length > 0 ? " \"" + filter + "\"" : ""))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                // The mode is the child's own; its failures never go to this
                // run's results file.
                psi.EnvironmentVariables["MT_TESTE_LISTAR"] = mode == "listar" ? "1" : "";
                psi.EnvironmentVariables["MT_TESTE_CONTINUAR"] = mode == "continuar" ? "1" : "";
                psi.EnvironmentVariables["MT_TESTE_RESULTADOS"] = "";
                psi.EnvironmentVariables["MT_TESTE_JANELA_MS"] = "1500";
                using (var p = Process.Start(psi))
                {
                    var output = p.StandardOutput.ReadToEndAsync();
                    var errors = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } Assert(false, "a autoverificação não terminou em 60 s: " + filter); }
                    p.WaitForExit();
                    return new[] { p.ExitCode.ToString(), output.Result + errors.Result };
                }
            };
            // What each failure must say (ASCII only: the console of the child
            // may carry accents in another code page).
            foreach (var c in new[] { new[] { "exce", "num evento da interface" },
                                      new[] { "caixa", "caixa sem resposta" },
                                      new[] { "resultado", "caixa sem resposta" },
                                      new[] { "edi", "janela esperando algu" },
                                      new[] { "outro erro", "outro erro no mesmo grupo" },
                                      new[] { "janela", "janela de teste vis" } })
            {
                var r = child(c[0], "normal");
                Assert(r[0] != "0", "a rodada terminou sem erro com \"" + c[0] + "\" proposital: " + r[1]);
                Assert(r[1].Contains(c[1]), "a rodada com \"" + c[0] + "\" proposital não disse o que houve: " + r[1]);
            }
            var all = child("", "listar");
            Assert(all[0] != "0", "no modo de listagem a rodada com violações terminou sem erro: " + all[1]);
            int avisos = all[1].Split(new[] { "AVISO" }, StringSplitOptions.None).Length - 1;
            Assert(avisos == 6, "no modo de listagem esperava 6 avisos, vieram " + avisos + ": " + all[1]);
            // Continuing (the mutation runs): each group fails with what
            // happened, and the run goes on to the next one.
            var cont = child("", "continuar");
            Assert(cont[0] != "0", "no modo de continuar a rodada com violações terminou sem erro: " + cont[1]);
            int falhas = cont[1].Split(new[] { "  FALHOU  " }, StringSplitOptions.None).Length - 1;
            Assert(falhas == 6, "no modo de continuar esperava 6 grupos com falha, vieram " + falhas + ": " + cont[1]);
            foreach (var said in new[] { "num evento da interface", "caixa sem resposta", "janela esperando algu", "outro erro no mesmo grupo", "janela de teste vis" })
                Assert(cont[1].Contains(said), "no modo de continuar a rodada não disse \"" + said + "\": " + cont[1]);
            var mine = Environment.GetEnvironmentVariable("MT_TESTE_RESULTADOS");
            if (!string.IsNullOrEmpty(mine) && File.Exists(mine))
                Assert(!File.ReadAllText(mine).Contains("proposital"), "as falhas propositais da autoverificação foram para o arquivo de resultados desta rodada");
        }

        // ------------------------------------------------------------------
        // 2.9.2: nothing visible is cut, nothing overlaps

        private static void TestLayoutHasNoCuts()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Macro de nome comprido para testar o corte da linha", "desktop"), "layout-pc");
            string emu = MacroLibrary.Save(StepsMacro("Emulador de teste", "emulator"), "layout-emu");
            MacroLibrary.Save(StepsMacro("Segundo da tela", "desktop"), "layout-pc-2");
            MacroLibrary.Save(StepsMacro("Terceiro da tela", "desktop"), "layout-pc-3");
            var one = new[] { typeof(string) };
            var none = new Type[0];
            try
            {
                using (var form = new MainForm())
                {
                    // Shown, but fully transparent: screen coordinates (which
                    // decide where the floating list opens) only exist once the
                    // window is real, and nobody watching the machine sees it.
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var pnlMain = FormField<Control>(form, "pnlMain");
                    var pnlCompact = FormField<Control>(form, "pnlCompact");
                    var lblInfo = FormField<TextLabel>(form, "lblInfo");
                    var lblStatus = FormField<TextLabel>(form, "lblStatus");
                    var seg = FormField<Segmented>(form, "segWhere");

                    InvokeForm(form, "LoadIntoSelected", one, pc);
                    CheckLayout(pnlMain, "1 vaga, Tela do PC com macro");
                    // Leaving the mode writes the app's own two-line message
                    // ("… continua na Biblioteca …") with the long name in it.
                    InvokeForm(form, "SwitchMacroMode", one, "emulator");
                    Assert(lblInfo.Text.IndexOf("continua na Biblioteca", StringComparison.Ordinal) >= 0,
                        "a troca de modo não explicou onde o macro ficou: " + lblInfo.Text);
                    CheckLayout(pnlMain, "1 vaga, Emulador depois de sair da Tela do PC");
                    InvokeForm(form, "SwitchMacroMode", one, "desktop");
                    Assert(lblInfo.Text.IndexOf("de volta", StringComparison.Ordinal) >= 0,
                        "voltar ao modo não anunciou o macro de volta: " + lblInfo.Text);
                    CheckLayout(pnlMain, "1 vaga, Tela do PC com o macro de volta");

                    // The longest headlines the window can show must fit the
                    // status line. In 3.0 the line shares its row with the
                    // chip, and a long headline takes the chip's room: each one
                    // is shown for real and measured where it lands.
                    var chip = FormField<Control>(form, "lblEmu");
                    var setStatus = typeof(MainForm).GetMethod("SetStatus", BindingFlags.Instance | BindingFlags.NonPublic);
                    foreach (var status in new[] { "Proporção da janela incompatível", "Tecla do lado 2 em uso",
                                                   "Não consegui abrir o autoclique", "Janela gravada fora de posição",
                                                   "Pausado: Roblox saiu da frente", "Parado: alvo mudou", "Configurações reiniciadas",
                                                   "Pronto" })
                    {
                        setStatus.Invoke(form, new object[] { status, Color.White });
                        int need = Draw.MeasureText(status, lblStatus.Font, 0f).Width;
                        Assert(need <= lblStatus.Width, "status \"" + status + "\" precisa de " + need + " px, a linha tem " + lblStatus.Width);
                        if (OwnVisibleState(chip))
                            Assert(lblStatus.Right <= chip.Left, "status \"" + status + "\" passa por baixo do chip");
                    }
                    setStatus.Invoke(form, new object[] { "Pronto", Color.White });
                    Assert(OwnVisibleState(chip), "com um título curto o chip devia aparecer");

                    seg.SelectedIndex = 0;
                    CheckLayout(pnlMain, "1 vaga, Emulador");
                    seg.SelectedIndex = 2;
                    CheckLayout(pnlMain, "1 vaga, Autoclique");
                    seg.SelectedIndex = 1;
                    CheckLayout(pnlMain, "1 vaga, Tela do PC de volta");

                    // The list opened from Trocar stays inside the window.
                    var picker = FormField<Control>(form, "picker");
                    var btnSwap = FormField<Control>(form, "btnSwap");
                    InvokeForm(form, "OpenPicker", new[] { typeof(Control) }, btnSwap);
                    // Control.Visible answers for the whole ancestry (the form is
                    // not shown here); the list's own flag is what matters.
                    Assert(OwnVisibleState(picker), "lista do Trocar não abriu");
                    int area = pnlMain.ClientSize.Height;
                    var belowAnchor = pnlMain.PointToClient(btnSwap.PointToScreen(new Point(0, btnSwap.Height + 4)));
                    // The whole point of the case: Trocar sits at the bottom of
                    // the window, so opening downwards would not fit.
                    Assert(belowAnchor.Y + picker.Height > area,
                        "o cenário não exerce a abertura para cima: a lista caberia abaixo (" +
                        belowAnchor.Y + "+" + picker.Height + " <= " + area + ")");
                    Assert(picker.Top >= 0 && picker.Bottom <= area,
                        "lista do Trocar sai da janela: top=" + picker.Top + " bottom=" + picker.Bottom + " área=" + area);
                    Assert(picker.Top < belowAnchor.Y, "a lista não subiu: top=" + picker.Top + " âncora=" + belowAnchor.Y);
                    picker.GetType().GetMethod("Close").Invoke(picker, null);

                    CheckCompactStrip(form, pnlCompact, "pílula, 1 linha");

                    InvokeForm(form, "AddSecondSlot", none);
                    InvokeForm(form, "LoadIntoSelected", one, emu);
                    CheckLayout(pnlMain, "2 vagas, emulador na 2ª");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    CheckLayout(pnlMain, "2 vagas, 1ª selecionada");
                    CheckCompactStrip(form, pnlCompact, "pílula, 2 linhas");

                    // 3.0: the drawer beside the core, both tabs, for a screen
                    // macro, an emulator one and an auto-clicker.
                    var drawer = FormField<Control>(form, "pnlDrawer");
                    var tabs = FormField<TabStrip>(form, "drawerTabs");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    foreach (int slot in new[] { 0, 1 })
                    {
                        InvokeForm(form, "SelectSlot", new[] { typeof(int) }, slot);
                        foreach (int tab in new[] { 0, 1 })
                        {
                            tabs.SelectedIndex = tab;
                            CheckLayout(form, "gaveta, vaga " + (slot + 1) + ", aba " + (tab == 0 ? "Como rodar" : "Detalhes"));
                        }
                    }
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    seg.SelectedIndex = 2;
                    Equal(2, seg.SelectedIndex, "a 1ª vaga não virou autoclique");
                    foreach (int tab in new[] { 0, 1 })
                    {
                        tabs.SelectedIndex = tab;
                        CheckLayout(form, "gaveta, autoclique, aba " + (tab == 0 ? "Como rodar" : "Detalhes"));
                    }
                    seg.SelectedIndex = 1;
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);

                    // The rail: open over the core, pinned beside it, icons only.
                    var rail = FormField<RailBar>(form, "rail");
                    rail.PointerInside = delegate { return true; };
                    rail.SimulateEnter();
                    rail.FireOpenTimer();
                    Assert(rail.IsOpen, "o trilho não abriu para a checagem");
                    CheckLayout(form, "trilho aberto por cima");
                    rail.Collapse();
                    foreach (var mode in new[] { "pinned", "icons", "hover" })
                    {
                        FormField<Settings>(form, "_settings").RailMode = mode;
                        InvokeForm(form, "ApplyLayout", none);
                        CheckLayout(form, "trilho " + mode);
                    }

                    // Every page of the rail, in the core's place.
                    foreach (var key in new[] { "biblioteca", "fluxos", "teclas", "aorodar", "setravar", "janela", "aparencia", "ajuda" })
                    {
                        InvokeForm(form, "GoToPage", new[] { typeof(string) }, key);
                        CheckLayout(form, "página " + key);
                        CheckPageMargins((ScrollHost)PageOf(form, key), "página " + key);
                        if (key == "setravar")
                        {
                            // The detectors and the action only show with the Vigia on.
                            var guard = (ToggleSwitch)PageField(PageOf(form, key), "_guard");
                            guard.Checked = true;
                            CheckLayout(form, "página " + key + " com o Vigia ligado");
                            CheckPageMargins((ScrollHost)PageOf(form, key), "página " + key + " com o Vigia ligado");
                            guard.Checked = false;
                        }
                    }
                    InvokeForm(form, "GoToPage", new[] { typeof(string) }, "controle");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static void CheckCompactStrip(MainForm form, Control pnlCompact, string label)
        {
            var slots = FormField<Array>(form, "_slots");
            var slot0 = slots.GetValue(0);
            string longest = "Ponteiro saiu da janela, foi coberto ou o mouse foi movido, e ainda mais texto do que cabe";
            // 3.6: the row says the macro's name (cut only past the strip's
            // widest) and why it stopped goes whole on the line under it.
            var macro = (Macro)slot0.GetType().GetField("Macro").GetValue(slot0);
            string name = macro.Name;
            macro.Name = longest;
            slot0.GetType().GetField("EndedStatus").SetValue(slot0, longest);
            slot0.GetType().GetField("EndedBadly").SetValue(slot0, true);
            InvokeForm(form, "EnterCompact", new Type[0]);
            InvokeForm(form, "UpdateCompact", new Type[0]);
            var main = FormField<Control>(form, "lblCompactMain");
            var stop = FormField<Control>(form, "btnCompactStop");
            var key = FormField<Control>(form, "lblCompactKey");
            var line = FormField<FlowStripLine>(form, "flowLine1");
            Assert(OwnVisibleState(line) && line.Value.Bold == longest, label + ": o motivo da parada não apareceu sob a linha (" + line.Value + ")");
            Assert(main.Text.IndexOf("…", StringComparison.Ordinal) > 0, label + ": o título coube inteiro, o caso não exerce o limite (\"" + main.Text + "\")");
            int limit = OwnVisibleState(key) ? key.Left : stop.Left;
            Assert(main.Right <= limit, label + ": título invade a tecla/botão (direita=" + main.Right + ", limite=" + limit + ")");
            Assert(pnlCompact.Controls.GetChildIndex(stop) < pnlCompact.Controls.GetChildIndex(main),
                label + ": o botão de parar fica atrás do texto");
            CheckLayout(pnlCompact, label);
            macro.Name = name;
            slot0.GetType().GetField("EndedBadly").SetValue(slot0, false);
            InvokeForm(form, "ExitCompact", new Type[0]);
            slot0.GetType().GetField("EndedStatus").SetValue(slot0, "");
        }

        private static void CheckLayout(Control root, string label)
        {
            var problems = new List<string>();
            WalkLayout(root, problems);
            Assert(problems.Count == 0, "cortes em \"" + label + "\":\n  " + string.Join("\n  ", problems.ToArray()));
        }

        private static void WalkLayout(Control parent, List<string> problems)
        {
            var visible = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (!OwnVisibleState(c)) continue;
                if (IsFloating(c)) continue;
                if (!LiesOver(c)) visible.Add(c);
                string name = Describe(c);
                // A page's content scrolls inside its host: it may be taller
                // than the host, and it moves up as it scrolls.
                bool scrolled = parent is ScrollHost && c == ((ScrollHost)parent).Content;
                if (!scrolled && (c.Left < 0 || c.Top < 0 || c.Right > parent.ClientSize.Width || c.Bottom > parent.ClientSize.Height))
                    problems.Add(name + " sai de " + Describe(parent) + ": " + c.Bounds + " em " + parent.ClientSize);

                // The 3.0 controls that draw their own text say what does not fit.
                var own = c as ICutCheck;
                if (own != null)
                {
                    var report = own.CutReport();
                    if (report != null) problems.Add(name + ": " + report);
                }

                var btn = c as IconButton;
                var lbl = c as TextLabel;
                if (lbl != null && lbl.Ellipsis) lbl = null;   // ends in "…" on purpose, whole text in the tooltip
                if (btn != null)
                {
                    if (btn.Width < btn.MinimumWidthForCaption)
                        problems.Add(name + " tem " + btn.Width + " px, o texto \"" + btn.Caption + "\" precisa de " + btn.MinimumWidthForCaption);
                }
                else if (lbl != null && !string.IsNullOrEmpty(lbl.Text) && lbl.LetterSpacing <= 0f)
                {
                    if (lbl.Wrap)
                    {
                        int need = Draw.MeasureWrappedHeight(lbl.Text, lbl.Font, lbl.Width);
                        if (need > lbl.Height)
                            problems.Add(name + " precisa de " + need + " px de altura, tem " + lbl.Height + ": \"" + lbl.Text + "\"");
                    }
                    else
                    {
                        int need = Draw.MeasureText(lbl.Text, lbl.Font, 0f).Width;
                        if (need > lbl.Width + 1)
                            problems.Add(name + " texto de " + need + " px em " + lbl.Width + ": \"" + lbl.Text + "\"");
                    }
                }
                WalkLayout(c, problems);
            }
            for (int i = 0; i < visible.Count; i++)
                for (int j = i + 1; j < visible.Count; j++)
                {
                    var a = visible[i];
                    var b = visible[j];
                    if (IsDecoration(a) || IsDecoration(b)) continue;
                    // Docked panels fill the whole client area by design.
                    if (a.Dock != DockStyle.None || b.Dock != DockStyle.None) continue;
                    if (a.Bounds.IntersectsWith(b.Bounds))
                        problems.Add(Describe(a) + " " + a.Bounds + " sobrepõe " + Describe(b) + " " + b.Bounds);
                }
        }

        // Dots and icons are placed inside the text they decorate on purpose.
        private static bool IsDecoration(Control c)
        {
            string n = c.GetType().Name;
            return n == "PulseDot" || n == "ImageView" || n == "IconView" || n == "Divider";
        }

        // Drawn over the others on purpose: the list of Trocar, the thin bar
        // of a scrolling page, and the rail when it opens over the content.
        private static bool IsFloating(Control c)
        {
            string n = c.GetType().Name;
            if (n == "MacroPicker" || n == "ScrollBarThin") return true;
            var rail = c as RailBar;
            return rail != null && rail.IsOpen;
        }

        // Over its siblings on purpose, but what is inside it is still checked.
        private static bool LiesOver(Control c) { return c is PageNotice; }

        private static string Describe(Control c)
        {
            return c.GetType().Name + (string.IsNullOrEmpty(c.Text) ? "" : "(\"" + c.Text + "\")");
        }

        private static Settings PlayerSettings(bool watchdog)
        {
            return new Settings
            {
                CountdownSec = 0,
                Watchdog = watchdog,
                FollowPath = false,
                LoopMode = "infinite",
                Speed = 1.0,
                JitterPx = 0,
                JitterPercent = 0
            };
        }

        private static Macro HoldMacro()
        {
            return new Macro
            {
                Target = "desktop",
                Steps = new List<Step>
                {
                    new Step { KindValue = StepKind.Hold, X = 10, Y = 10, X2 = 10, Y2 = 10,
                               DurationMs = 60000, DelayAfterMs = 1000 }
                }
            };
        }

        private static void TestPlayerCancellation()
        {
            var input = new FakeInput();
            var player = new Player();
            player.Start(HoldMacro(), PlayerSettings(false), input, null, null, "", 0);
            Assert(input.HoldStarted.WaitOne(2000), "hold não começou");
            var elapsed = Stopwatch.StartNew();
            Assert(player.StopAndWait(1500), "player não encerrou dentro do limite");
            elapsed.Stop();
            Assert(elapsed.ElapsedMilliseconds < 1200, "parada demorou demais");
            Assert(input.CancelCalls > 0, "Stop não chamou Cancel no input");
            Assert(!input.Pressed && input.ReleaseCalls > 0, "botão ficou pressionado");
        }

        private static void TestHealthDuringAction()
        {
            var input = new FakeInput();
            var player = new Player();
            int healthy = 1;
            player.Start(HoldMacro(), PlayerSettings(true), input,
                delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) != 0; }, null, "pausado", 0);
            Assert(input.HoldStarted.WaitOne(2000), "hold protegido não começou");
            Interlocked.Exchange(ref healthy, 0);
            Assert(WaitUntil(delegate { return input.ReleaseCalls >= 1; }, 1500), "perda de foco não soltou o botão");
            Interlocked.Exchange(ref healthy, 1);
            Assert(WaitUntil(delegate { return input.HoldCalls >= 2; }, 2500), "passo interrompido não foi repetido");
            Assert(player.StopAndWait(1500), "player protegido não encerrou");
            Assert(!input.Pressed, "botão ficou pressionado após recuperação/parada");
        }

        private static void TestImmediateRestart()
        {
            var player = new Player();
            var firstInput = new FakeInput();
            var secondInput = new FakeInput();
            var first = new Macro
            {
                Steps = new List<Step> { new Step { KindValue = StepKind.Tap, X = 1, Y = 1, DelayAfterMs = 0 } }
            };
            var once = PlayerSettings(false);
            once.LoopMode = "count";
            once.LoopCount = 1;
            int restarted = 0;
            player.Finished += delegate
            {
                if (Interlocked.Exchange(ref restarted, 1) != 0) return;
                player.Start(HoldMacro(), PlayerSettings(false), secondInput, null, null, "", 0);
            };
            player.Start(first, once, firstInput, null, null, "", 0);
            Assert(secondInput.HoldStarted.WaitOne(2000), "Start chamado em Finished foi recusado pelo worker antigo");
            Assert(player.IsRunning, "novo run não permaneceu ativo");
            Assert(player.StopAndWait(1500), "novo run não encerrou");
        }

        private static void TestStepCancellation()
        {
            var input = new FakeInput();
            var done = new ManualResetEvent(false);
            bool result = true;
            var handle = Player.TestStep(HoldMacro().Steps[0], input, delegate(bool ok) { result = ok; done.Set(); });
            Assert(input.HoldStarted.WaitOne(2000), "teste de hold não começou");
            handle.Dispose();
            Assert(done.WaitOne(1500), "teste do editor não respondeu ao cancelamento");
            Assert(!result, "teste cancelado informou sucesso");
            Assert(!input.Pressed, "teste cancelado deixou botão pressionado");
        }

        private static bool WaitUntil(Func<bool> condition, int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                if (condition()) return true;
                Thread.Sleep(10);
            }
            return condition();
        }

        private static void TestRecorderTiming()
        {
            using (var recorder = new Recorder())
            {
                var recorderType = typeof(Recorder);
                var captureType = recorderType.GetNestedType("Capture", BindingFlags.NonPublic);
                var captures = (IList)recorderType.GetField("_captures", BindingFlags.Instance | BindingFlags.NonPublic)
                                                  .GetValue(recorder);
                captures.Add(NewCapture(captureType, 10, 10, 10, 10, 0, 100));
                captures.Add(NewCapture(captureType, 20, 20, 20, 20, 600, 1100));
                var build = recorderType.GetMethod("Build", BindingFlags.Instance | BindingFlags.NonPublic);
                var steps = (List<Step>)build.Invoke(recorder, null);
                Equal(2, steps.Count, "gravador não construiu dois passos");
                Equal(500, steps[0].DelayAfterMs, "pausa contou down-to-down em vez de release-to-down");
                Equal(0, steps[1].DelayAfterMs, "montagem sem término gravado inventou pausa final");
                Equal(StepKind.Hold, steps[1].KindValue, "hold não foi classificado");
                Equal(500, steps[1].DurationMs, "duração do hold mudou");
            }
        }

        private static void TestAdbCancellationBarrier()
        {
            var adb = UninitializedAdb();
            int staleGeneration = adb.CancellationGeneration;
            adb.CloseShell();
            Assert(adb.Run("input tap 1 1", 1000, staleGeneration) == null,
                   "comando de uma geracao cancelada foi aceito");
            Assert((adb.LastError ?? "").IndexOf("cancelado", StringComparison.OrdinalIgnoreCase) >= 0,
                   "cancelamento por geracao nao foi diagnosticado");

            var delayed = UninitializedAdb();
            var input = new AdbInput(delayed);
            int checks = 0;
            bool sent = input.Tap(1, 1, delegate
            {
                // First check is before Thread.Start; the worker must check a
                // second time before it is allowed to enter ADB.
                return Interlocked.Increment(ref checks) >= 2;
            });
            Assert(!sent, "worker cancelado informou envio");
            Assert(checks >= 2, "worker ADB nao rechecava cancelamento ao iniciar");
            Assert(string.IsNullOrEmpty(delayed.LastError), "worker cancelado chegou a tentar abrir ADB");
        }

        // Keep the installed adapter when present. The tests simulate a closed
        // player, so the chip worker never has to start an ADB process.
        private static void SupplyChipAdb(MainForm form)
        {
            if (FormField<Adb>(form, "_adb") == null)
                SetField(typeof(MainForm), form, "_adb", UninitializedAdb());
        }

        // The first emulator check used to start in the constructor. When it
        // finished before the window had a handle, its answer could not be
        // queued, the flag stayed set and every later check returned at once:
        // "verificando..." for the whole session (and, up to 2.9.2, Rodar
        // refused). The window is shown only after that check would be over.
        private static void TestEmuCheckNeverSticks()
        {
            ResetFormState();
            var previousPlayers = Emulator.PlayersForTests;
            int checks = 0;
            Emulator.PlayersForTests = delegate
            {
                Interlocked.Increment(ref checks);
                return new List<Emulator.Player>();
            };
            try
            {
                using (var form = new MainForm())
                {
                    SupplyChipAdb(form);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "emulator");
                    var chip = FormField<TextLabel>(form, "lblEmu");
                    Assert(!form.IsHandleCreated && !FormField<bool>(form, "_emuChecking"),
                        "a verificação começou antes de a janela poder receber a resposta");
                    StringContains(chip.Text, "Procurando o BlueStacks", "o chip não começou no estado de espera do emulador");
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Show();
                    Assert(PumpUntil(delegate
                    {
                        return Volatile.Read(ref checks) > 0 && !FormField<bool>(form, "_emuChecking") &&
                            chip.Text == "BlueStacks fechado";
                    }, 5000), "a checagem não retornou ao chip da janela: " + chip.Text);
                    Equal(chip.Text, FormField<string>(form, "_emuChipText"), "a resposta da checagem não ficou guardada");
                    form.Hide();
                }
            }
            finally { Emulator.PlayersForTests = previousPlayers; ResetFormState(); }
        }

        // While an emulator macro runs no check runs (the macro owns ADB). The
        // chip then showed the "verificando..." placeholder for the whole run
        // whenever the window refreshed; it keeps the last answer instead.
        private static void TestEmuChipKeepsLastAnswer()
        {
            ResetFormState();
            var previousPlayers = Emulator.PlayersForTests;
            Emulator.PlayersForTests = delegate { return new List<Emulator.Player>(); };
            try
            {
                using (var form = new MainForm())
                {
                    SupplyChipAdb(form);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "emulator");
                    InvokeForm(form, "ApplyEmuStatus",
                        new[] { typeof(bool), typeof(bool), typeof(int), typeof(int), typeof(string), typeof(string) },
                        true, true, 1280, 720, null, null);
                    var chip = FormField<TextLabel>(form, "lblEmu");
                    Equal("BlueStacks aberto", chip.Text, "o chip não recebeu a resposta inicial");
                    chip.Text = ""; // Require a redraw from the saved answer.
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var macro = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
                    macro.Target = "emulator";
                    var running = slot.GetType().GetField("Running");
                    running.SetValue(slot, true);   // state only: no player
                    try
                    {
                        InvokeForm(form, "UpdateTargetUi", new[] { typeof(bool) }, false);
                        Equal("BlueStacks aberto", chip.Text, "o chip não restaurou a última resposta enquanto o macro rodava");
                        StringContains(FormField<ToolTip>(form, "_tips").GetToolTip(chip), "1280×720",
                            "o chip perdeu a última resolução durante a execução");
                    }
                    finally { running.SetValue(slot, false); }
                }
            }
            finally { Emulator.PlayersForTests = previousPlayers; ResetFormState(); }
        }

        // emulator-5554 is BlueStacks only if BlueStacks is the program
        // listening on 5555. The owner lookup runs on a real socket of this
        // test; the decision on top of it with a stand-in owner.
        private static void TestAdbPortOwner()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            string mine;
            using (var me = Process.GetCurrentProcess()) mine = Path.GetDirectoryName(me.MainModule.FileName);
            try
            {
                Equal((bool?)true, Adb.PortOwnedBy(port, mine), "o programa dono da porta não foi reconhecido");
                Equal((bool?)false, Adb.PortOwnedBy(port, @"C:\Program Files\BlueStacks_nxt"),
                    "outro programa na porta foi tomado pelo BlueStacks");
            }
            finally { listener.Stop(); }
            Equal((bool?)null, Adb.PortOwnedBy(port, mine), "porta sem ninguém ouvindo não pode ter dono");

            var ports = new HashSet<int> { 5555 };
            int got;
            Assert(!Adb.AcceptEmulatorSerial("emulator-5554", "", ports, true, delegate(int p) { return false; }, out got),
                "emulator-5554 aceito com outro programa ouvindo na 5555");
            Assert(Adb.AcceptEmulatorSerial("emulator-5554", "", ports, true, delegate(int p) { return true; }, out got) && got == 5555,
                "emulator-5554 do próprio BlueStacks recusado");
            Assert(Adb.AcceptEmulatorSerial("emulator-5554", "", ports, true, delegate(int p) { return null; }, out got),
                "sem saber o dono, a regra da porta deixou de valer");
            Assert(!Adb.AcceptEmulatorSerial("127.0.0.1:5555", "", ports, true, delegate(int p) { return false; }, out got),
                "127.0.0.1:5555 aceito com outro programa na porta");
        }

        private static void TestAdbConnectOnlyWhenUseful()
        {
            Assert(Adb.ShouldTryConnect(0, 0, true) && Adb.ShouldTryConnect(0, 0, null),
                "sem dispositivo nenhum, o connect na porta do BlueStacks devia ser tentado");
            Assert(!Adb.ShouldTryConnect(0, 0, false), "connect tentado com o ADB desligado");
            Assert(!Adb.ShouldTryConnect(0, 1, true), "connect tentado com o BlueStacks já listado (offline/recusado)");
            Assert(!Adb.ShouldTryConnect(1, 0, true), "connect tentado com o dispositivo já achado");
        }

        private static void TestTypingKeyNeedsConsent()
        {
            Assert(Hotkey.TakesTypingKey(new Hotkey(0, Keys.R)), "R sozinha não foi vista como tecla de digitação");
            Assert(Hotkey.TakesTypingKey(new Hotkey(Native.MOD_SHIFT, Keys.R)), "Shift + R ainda digita R");
            Assert(Hotkey.TakesTypingKey(new Hotkey(0, Keys.Space)), "Espaço sozinho não foi visto como tecla do jogo");
            Assert(!Hotkey.TakesTypingKey(new Hotkey(Native.MOD_CONTROL, Keys.R)), "Ctrl + R foi tratada como digitação");
            foreach (var free in new[] { Keys.F8, Keys.Pause, Keys.Scroll, Keys.Home, Keys.F24 })
                Assert(!Hotkey.TakesTypingKey(new Hotkey(0, free)), free + " foi tratada como digitação");

            // 3.0: the question comes the moment such a key is pressed in a
            // field of the Teclas page. "Trocar a tecla" keeps the previous one
            // (and waits for another); "Usar mesmo assim" saves it.
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "GoToPage", new[] { typeof(string) }, "teclas");
                    var page = FormField<System.Collections.IDictionary>(form, "_pages")["teclas"];
                    var play = (HotkeyCapture)page.GetType().GetField("_play", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    var settings = FormField<Settings>(form, "_settings");
                    var before = settings.PlayKey.Display();

                    var box = PressKeyAnswering(play, Keys.E, "Trocar a tecla");
                    Assert(box != null && string.Join(" ", box).IndexOf("E sozinha", StringComparison.Ordinal) >= 0,
                        "E como tecla de rodar não pediu confirmação: " + (box == null ? "nenhuma pergunta" : string.Join(" | ", box)));
                    Equal(before, settings.PlayKey.Display(), "\"Trocar a tecla\" não manteve a tecla anterior");
                    Equal(before, play.Value.Display(), "o campo não voltou à tecla anterior");

                    box = PressKeyAnswering(play, Keys.E, "Usar mesmo assim");
                    Assert(box != null, "a segunda tentativa não perguntou");
                    Equal("E", settings.PlayKey.Display(), "\"Usar mesmo assim\" não guardou a tecla");
                    Equal("E", SavedSettings().PlayKey.Display(), "a tecla escolhida não foi gravada no settings.json na hora");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // The settings as they are on disk now.
        internal static Settings SavedSettings()
        {
            return new System.Web.Script.Serialization.JavaScriptSerializer()
                .Deserialize<Settings>(File.ReadAllText(Settings.FilePath, System.Text.Encoding.UTF8));
        }

        // Presses `key` in a key field, the way a person does, and answers the
        // question that may come with the button captioned `answer` (null:
        // closes it). Returns the texts of the question, or null if none came.
        internal static string[] PressKeyAnswering(HotkeyCapture field, Keys key, string answer)
        {
            string[] seen = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    var texts = new List<string> { box.Text };
                    IconButton pick = null;
                    foreach (var c in Tree(box))
                    {
                        var t = c as TextLabel;
                        if (t != null) texts.Add(t.Text);
                        var b = c as IconButton;
                        if (b != null && b.Caption == answer) pick = b;
                    }
                    seen = texts.ToArray();
                    if (pick != null) ClickControl(pick); else box.Close();
                    return;
                }
            };
            watch.Start();
            try
            {
                var capture = typeof(HotkeyCapture).GetMethod("CaptureKey", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(capture != null, "HotkeyCapture.CaptureKey sumiu");
                capture.Invoke(field, new object[] { key, false, false, false });
            }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        // The pause headline followed only the first cause. The test holds a
        // run in pause and changes the cause; each change must be announced.
        private static void TestPauseFollowsReason()
        {
            var player = new Player();
            int phase = 0;   // 0 healthy, 1 cause A, 2 cause B, 3 healthy again
            string reason = "";
            var seen = new List<string>();
            player.PauseDetail = delegate { return reason; };
            player.StateChanged += delegate(PlayerState st, string msg)
            {
                if (st == PlayerState.Paused) lock (seen) seen.Add(reason);
            };
            Func<bool> healthy = delegate
            {
                int p = Thread.VolatileRead(ref phase);
                if (p == 1) { reason = "A"; return false; }
                if (p == 2) { reason = "B"; return false; }
                reason = "";
                return true;
            };
            var macro = new Macro { Target = "emulator", LoopMode = "infinite", Speed = 1 };
            macro.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 50 });
            player.Start(macro, PlayerSettings(true), new FakeInput(), healthy, null, "Pausado", 0);
            try
            {
                Assert(WaitUntil(delegate { return player.CyclesDone >= 1; }, 3000), "o macro não começou");
                Thread.VolatileWrite(ref phase, 1);
                Assert(WaitUntil(delegate { lock (seen) return seen.Contains("A"); }, 5000), "a primeira causa não pausou");
                Thread.VolatileWrite(ref phase, 2);
                Assert(WaitUntil(delegate { lock (seen) return seen.Contains("B"); }, 5000),
                    "a pausa não anunciou a causa nova (só viu: " + string.Join(", ", seen.ToArray()) + ")");
                Thread.VolatileWrite(ref phase, 3);
            }
            finally { Assert(player.StopAndWait(3000), "o macro não parou"); }
        }

        // Recorder.KeepOnWindow straight on captures: the window filter, a
        // capture without an area, and the kind of a step across a scale.
        private static void TestKeepOnWindowRules()
        {
            var rt = typeof(Recorder);
            var captureType = rt.GetNestedType("Capture", BindingFlags.NonPublic);
            Func<Recorder, IList> capturesOf = delegate(Recorder r)
            { return (IList)rt.GetField("_captures", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r); };
            Action<Recorder> onGame = delegate(Recorder r)
            {
                var apps = (IDictionary)rt.GetField("_apps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r);
                apps[1001u] = FakeTally(rt, @"C:\Jogos\jogo1.exe", 1);
            };
            Func<Recorder, int, int, int, int, long, Rectangle, IntPtr, bool, object> add =
                delegate(Recorder r, int x, int y, int x2, int y2, long down, Rectangle client, IntPtr root, bool hasClient)
                {
                    var c = NewCapture(captureType, x, y, x2, y2, down, down + 60);
                    SetField(captureType, c, "Pid", 1001u);
                    SetField(captureType, c, "Root", root);
                    SetField(captureType, c, "Client", client);
                    SetField(captureType, c, "HasClient", hasClient);
                    capturesOf(r).Add(c);
                    return c;
                };
            Rectangle area;
            bool hasArea;
            int dropped;
            var game = new Rectangle(0, 0, 1920, 1080);
            IntPtr main = new IntPtr(111), other = new IntPtr(222);

            // Another window of the same program, and a take without an area.
            var r1 = new Recorder();
            onGame(r1);
            add(r1, 100, 100, 100, 100, 0, game, main, true);
            add(r1, 200, 100, 200, 100, 800, game, other, true);
            add(r1, 300, 100, 300, 100, 1600, game, main, false);
            add(r1, 400, 100, 400, 100, 2400, game, main, true);
            var steps = r1.KeepOnWindow(@"C:\Jogos\jogo1.exe", main, out area, out hasArea, out dropped);
            Equal(2, steps.Count, "a outra janela do jogo, ou o clique sem área, virou passo");
            Equal(2, dropped, "cliques deixados de fora");

            // A 9 px slip on a 1280×720 area, moved onto 1920×1080: still a tap.
            var r2 = new Recorder();
            onGame(r2);
            add(r2, 500, 400, 509, 400, 0, new Rectangle(400, 300, 1280, 720), main, true);
            for (int i = 1; i <= 3; i++) add(r2, 100 * i, 100, 100 * i, 100, 800 * i, game, main, true);
            steps = r2.KeepOnWindow(@"C:\Jogos\jogo1.exe", main, out area, out hasArea, out dropped);
            Equal(game, area, "área de referência");
            Equal(150, steps[0].X, "toque fora do lugar depois da escala");
            Assert(steps[0].KindValue == StepKind.Tap, "um toque virou " + steps[0].KindValue + " só por mudar de escala");

            // A 15 px drag on 1920×1080, moved onto 1280×720 (10 px): still a drag.
            var r3 = new Recorder();
            onGame(r3);
            add(r3, 900, 600, 915, 600, 0, game, main, true);
            var small = new Rectangle(0, 0, 1280, 720);
            for (int i = 1; i <= 3; i++) add(r3, 100 * i, 100, 100 * i, 100, 800 * i, small, main, true);
            steps = r3.KeepOnWindow(@"C:\Jogos\jogo1.exe", main, out area, out hasArea, out dropped);
            Assert(steps[0].KindValue == StepKind.Swipe, "um arrasto virou " + steps[0].KindValue + " só por mudar de escala");
        }

        // A step added by hand in a bound macro starts inside the game, even
        // when the live picture is the whole desktop; and Salvar points at a
        // step outside the window instead of closing and losing everything.
        private static void TestEditorNewStepAndSaveCheck()
        {
            Equal(-1, EditorForm.FirstStepOutside(new List<Step> { new Step { X = 150, Y = 150 } }, new Rectangle(100, 100, 800, 600)),
                "passo dentro foi dado como fora");
            Equal(1, EditorForm.FirstStepOutside(new List<Step>
                {
                    new Step { X = 150, Y = 150 },
                    new Step { KindValue = StepKind.Swipe, X = 150, Y = 150, X2 = 950, Y2 = 150 }
                }, new Rectangle(100, 100, 800, 600)), "o fim de um arrasto fora não foi apontado");
            Equal(-1, EditorForm.FirstStepOutside(new List<Step> { new Step { X = 5000, Y = 5000 } }, Rectangle.Empty),
                "sem área, nada pode ser recusado");

            ResetFormState();
            var settings = new Settings();
            var macro = new Macro { Target = "desktop", Resolution = "1920x1080", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = 150, Y = 150, X2 = 150, Y2 = 150, DelayAfterMs = 500 });
            using (var overlay = new OverlayForm())
            using (var editor = new EditorForm(macro, null, overlay, Theme.Resolve(settings), settings,
                       delegate { return RenderSurface.Desktop(new Rectangle(0, 0, 1920, 1080)); }, null))
            {
                editor.NewStepArea = new Rectangle(100, 100, 800, 600);
                typeof(EditorForm).GetMethod("AddStep", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, null);
                var added = macro.Steps[macro.Steps.Count - 1];
                Equal(new Point(500, 400), new Point(added.X, added.Y), "passo novo fora da janela do jogo");

                // A number typed outside the window: Salvar stays in the editor.
                editor.AllowedArea = new Rectangle(100, 100, 800, 600);
                added.X = 5000; added.X2 = 5000;
                typeof(EditorForm).GetMethod("SaveAndClose", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, null);
                Assert(!editor.Accepted, "o Salvar aceitou um passo fora da janela (as edições se perderiam depois)");
                var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                Assert(hint.Text.IndexOf("passo 2", StringComparison.Ordinal) >= 0, "o editor não apontou o passo fora: " + hint.Text);
            }

            // BlueStacks minimized: "Mostrar" refuses, so the hint must not offer it.
            var emu = new Macro { Target = "emulator", Resolution = "1280x720" };
            using (var overlay = new OverlayForm())
            using (var editor = new EditorForm(emu, null, overlay, Theme.Resolve(settings), settings,
                       delegate { return new RenderSurface { Pid = 4321, Minimized = true, Scale = 1.0, AndroidW = 1280, AndroidH = 720 }; }, null))
            {
                typeof(EditorForm).GetMethod("AddStep", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, null);
                var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                Assert(hint.Text.IndexOf("Mostrar", StringComparison.Ordinal) < 0,
                    "com o BlueStacks minimizado, a dica mandou usar \"Mostrar\": " + hint.Text);
            }
        }

        // An emulator step outside the Android screen was tapped at its edge.
        private static void TestEmulatorStepOutsideScreen()
        {
            var inside = new Macro { Target = "emulator", Resolution = "1280x720" };
            inside.Steps.Add(new Step { X = 1279, Y = 719, X2 = 1279, Y2 = 719 });
            Equal(-1, MainForm.FirstStepOutsideScreen(inside), "passo no último pixel foi dado como fora");
            var outside = new Macro { Target = "emulator", Resolution = "1280x720" };
            outside.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10 });
            outside.Steps.Add(new Step { X = 12800, Y = 10, X2 = 12800, Y2 = 10 });
            Equal(1, MainForm.FirstStepOutsideScreen(outside), "passo fora da tela do emulador");

            // Through the app's own Rodar: refused before any ADB command.
            ResetFormState();
            MacroLibrary.Ensure();
            outside.Name = "Fora da tela";
            var path = MacroLibrary.Save(outside, "fora-da-tela");
            try
            {
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    Assert(!(bool)slot.GetType().GetField("Running").GetValue(slot), "o macro com passo fora da tela começou a rodar");
                    Equal("Passo fora da tela", FormField<TextLabel>(form, "lblStatus").Text, "motivo da recusa");
                    // 3.0: the emulator's refusals go through RefusePlay, so the
                    // slot line and the strip say it too (the card may be
                    // hidden behind the strip).
                    Equal("Passo fora da tela", (string)slot.GetType().GetField("RefusedWhy").GetValue(slot), "a recusa do emulador não chegou à linha da vaga");
                    Equal("Passo fora da tela", FormField<SlotRow>(form, "slotRow0").State, "a linha da vaga não mostra a recusa");
                }
            }
            finally { ResetFormState(); }
        }

        // "ADB desligado no BlueStacks" is said only when the file says so.
        private static void TestAdbOptionParsing()
        {
            Func<string, bool?> parse = delegate(string text) { return Adb.ParseAdbAccessFlag(new StringReader(text)); };
            Equal((bool?)false, parse("bst.instance.Pie64.adb_port=\"5555\"\nbst.enable_adb_access=\"0\"\n"), "opção desligada");
            Equal((bool?)true, parse("bst.enable_adb_access=\"1\"\nbst.enable_adb_remote_access=\"0\"\n"), "opção ligada");
            Equal((bool?)null, parse("bst.enable_adb_remote_access=\"0\"\n"), "sem a opção no arquivo, nada pode ser afirmado");
        }

        // A drag released over this app's compact strip is not a click in
        // another program; counting it made a one-game take look mixed.
        private static void TestRecorderIgnoresOwnWindows()
        {
            var recorder = new Recorder();
            var rt = typeof(Recorder);
            uint me;
            using (var p = Process.GetCurrentProcess()) me = (uint)p.Id;
            rt.GetField("_ownPid", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(recorder, me);
            var tally = rt.GetMethod("Tally", BindingFlags.Instance | BindingFlags.NonPublic);
            var apps = (IDictionary)rt.GetField("_apps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recorder);
            using (var window = new QuietForm { ShowInTaskbar = false })
            {
                tally.Invoke(recorder, new object[] { window.Handle, me });
                Equal(0, apps.Count, "clique na janela do próprio MacroTouch contado como outro programa");
                tally.Invoke(recorder, new object[] { window.Handle, me + 1 });
                Equal(1, apps.Count, "clique em outro programa não foi contado");
            }
        }

        // An unreadable settings.json is set aside and defaults are loaded;
        // the app then says "reiniciadas", not a mere "aviso".
        private static void TestSettingsResetIsReported()
        {
            ResetFormState();
            try
            {
                File.WriteAllText(Settings.FilePath, "{ isto não é json", System.Text.Encoding.UTF8);
                Settings.Load();
                Assert(Settings.LoadWasReset, "settings ilegível não foi dado como reiniciado");
                Assert(new Settings().Save(), "settings não salvou: " + Settings.LastSaveError);
                Settings.Load();
                Assert(!Settings.LoadWasReset, "settings válido foi dado como reiniciado");
            }
            finally
            {
                ResetFormState();
                foreach (var kept in Directory.GetFiles(Settings.Dir, "settings-com-erro*.json"))
                    File.Delete(kept);
            }
        }

        // The periodic emulator check waits only while an EMULATOR macro runs
        // (it owns ADB then). A PC macro or auto-clicker in the other slot
        // left the chip on "verificando..." for the whole run.
        private static void TestEmulatorBusyRule()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    var busy = typeof(MainForm).GetProperty("EmulatorBusy", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(busy != null, "EmulatorBusy sumiu");
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var st = slot.GetType();
                    var macro = (Macro)st.GetField("Macro").GetValue(slot);
                    st.GetField("Running").SetValue(slot, true);   // state only: no player
                    try
                    {
                        macro.Target = "desktop";
                        Assert(!(bool)busy.GetValue(form, null), "macro do PC rodando travou a checagem do emulador");
                        macro.Kind = "autoclick";
                        Assert(!(bool)busy.GetValue(form, null), "autoclique rodando travou a checagem do emulador");
                        macro.Kind = "";
                        macro.Target = "emulator";
                        Assert((bool)busy.GetValue(form, null), "macro do emulador rodando não ocupou o ADB");
                    }
                    finally { st.GetField("Running").SetValue(slot, false); }
                }
            }
            finally { ResetFormState(); }
        }

        // "ADB desligado no BlueStacks" as the headline beside a sentence
        // about something else told two stories. Every error goes through
        // SetError/SetProblem, so the pair is checked there.
        private static void TestAdbProblemFollowsError()
        {
            var adb = UninitializedAdb();
            var setProblem = typeof(Adb).GetMethod("SetProblem", BindingFlags.Instance | BindingFlags.NonPublic);
            var setError = typeof(Adb).GetMethod("SetError", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(setProblem != null && setError != null, "SetProblem/SetError sumiram");
            setProblem.Invoke(adb, new object[] { Adb.ProblemOff });
            Equal(Adb.ProblemOff[0], adb.DeviceProblem, "título do problema");
            Equal(Adb.ProblemOff[1], adb.DeviceProblemPause, "título da pausa");
            Equal(Adb.ProblemOff[2], adb.LastError, "explicação do problema");
            Equal("Pausado: ADB desligado", MainForm.EmulatorPauseWhy(adb), "pausa do emulador com o ADB desligado");
            setError.Invoke(adb, new object[] { "Não consegui listar os dispositivos ADB." });
            Assert(adb.DeviceProblem == null && adb.DeviceProblemPause == null,
                "o título \"" + adb.DeviceProblem + "\" ficou ao lado de um erro novo");
            Equal("Pausado: emulador não responde", MainForm.EmulatorPauseWhy(adb), "pausa do emulador sem problema conhecido");
        }

        private static Adb UninitializedAdb()
        {
            var adb = (Adb)FormatterServices.GetUninitializedObject(typeof(Adb));
            SetField(typeof(Adb), adb, "_gate", new object());
            SetField(typeof(Adb), adb, "_shellGate", new object());
            // 3.4: the key shell's own lock and state (Dispose closes it too).
            SetField(typeof(Adb), adb, "_keyGate", new object());
            SetField(typeof(Adb), adb, "_keyStateGate", new object());
            SetField(typeof(Adb), adb, "_keysDown", new System.Collections.Generic.List<int>());
            SetField(typeof(Adb), adb, "_keysConfirmed", new System.Collections.Generic.HashSet<int>());
            return adb;
        }

        private static object NewCapture(Type type, int x, int y, int x2, int y2, long down, long up)
        {
            var value = Activator.CreateInstance(type, true);
            SetField(type, value, "X", x); SetField(type, value, "Y", y);
            SetField(type, value, "X2", x2); SetField(type, value, "Y2", y2);
            SetField(type, value, "DownMs", down); SetField(type, value, "UpMs", up);
            return value;
        }

        private static void SetField(Type type, object value, string name, object fieldValue)
        {
            type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(value, fieldValue);
        }

        // Only counts what the player sends: nothing reaches the mouse or the
        // emulator.
        private sealed class CountingInput : IMacroInput
        {
            private int _taps;
            public int Taps { get { return Interlocked.CompareExchange(ref _taps, 0, 0); } }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Tap(int x, int y, Func<bool> cancelled) { Interlocked.Increment(ref _taps); return cancelled == null || !cancelled(); }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return Tap(x1, y1, cancelled); }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return Tap(x, y, cancelled); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return Tap(0, 0, cancelled); }
            public void Cancel() { }
        }

        private sealed class FakeInput : IMacroInput
        {
            private readonly ManualResetEvent _cancel = new ManualResetEvent(false);
            private int _holdCalls, _releaseCalls, _cancelCalls;
            private volatile bool _pressed;
            public readonly ManualResetEvent HoldStarted = new ManualResetEvent(false);

            public int HoldCalls { get { return Interlocked.CompareExchange(ref _holdCalls, 0, 0); } }
            public int ReleaseCalls { get { return Interlocked.CompareExchange(ref _releaseCalls, 0, 0); } }
            public int CancelCalls { get { return Interlocked.CompareExchange(ref _cancelCalls, 0, 0); } }
            public bool Pressed { get { return _pressed; } }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }

            public bool Tap(int x, int y, Func<bool> cancelled) { return cancelled == null || !cancelled(); }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled)
            { return Hold(x1, y1, durationMs, cancelled); }

            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled)
            {
                Interlocked.Increment(ref _holdCalls);
                _pressed = true;
                HoldStarted.Set();
                try
                {
                    while (true)
                    {
                        if (_cancel.WaitOne(5)) return false;
                        if (cancelled != null && cancelled()) return false;
                    }
                }
                finally
                {
                    _pressed = false;
                    Interlocked.Increment(ref _releaseCalls);
                }
            }

            public bool Move(int x, int y) { return true; }
            public bool Press() { _pressed = true; return true; }
            public bool Release() { _pressed = false; Interlocked.Increment(ref _releaseCalls); return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return cancelled == null || !cancelled(); }
            public void Cancel() { Interlocked.Increment(ref _cancelCalls); _cancel.Set(); }
        }
    }
}
