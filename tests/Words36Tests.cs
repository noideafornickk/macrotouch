using System;
using System.Collections.Generic;
using System.Drawing;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: what every screen says of a flow and of a macro, from one place:
    // the numbers of the stages, the words of a reaction, why the flow does
    // not get somewhere, how a run ended, and a macro's steps in words. No
    // window here.
    internal static partial class RegressionTests
    {
        private static void RegisterWords36Tests()
        {
            Run("3.6 lugares: número por etapa, letra na bifurcação, espera sem número e caminho de qualquer etapa", TestPlaces36);
            Run("3.6 palavras da reação: o que faz e para onde vai, iguais no mapa e no painel", TestReactionWords36);
            Run("3.6 alcance: por que o fluxo não chega a uma etapa, a primeira causa no caminho", TestUnreached36);
            Run("3.6 mudar de lugar: a volta que perdeu o destino vai para a primeira etapa", TestMendBacks36);
            Run("3.6 recuperação: outra reação ali não cria uma espera sem saída", TestBesideInRecovery36);
            Run("3.6 recuperação ensinada: o que falta, na ordem, até o motor aceitar", TestRecoveryNeeds36);
            Run("3.6 fim de um fluxo: a causa do motor é dita uma vez, sem 'fluxo parado' repetido", TestStopWords36);
            Run("3.6 faixa: contagem, pausa com o que fazer e quem usa o mouse", TestStripWords36);
            Run("3.6 limite: a espera e a etapa sem macro são chamadas pelo nome certo", TestNodeSaid36);
            Run("3.6 passos: tempo, lugar e pausa de cada um somam a volta do macro", TestStepTimes36);
            Run("3.6 passos em palavras: clique, arrasto, tecla segurada, imagem procurada e o resumo", TestStepNames36);
            Run("3.6 passos: a área é a do jogo gravado; sem ela, até onde os cliques vão", TestStepArea36);
            Run("3.6 tempo em palavras: segundos, minutos e horas, sem virar 60 s", TestTimeWords36);
        }

        // The main forks in two; the first way has a stage after it. Beside
        // them, one that waits and then runs, and one of any stage.
        private static Flow ForkFlow36(out Reaction a, out Reaction b, out Reaction afterA, out Reaction any)
        {
            var f = new Flow { Name = "Bifurca", Main = "Entrar.json" };
            a = Reaction35("Barra", "switch");
            a.Next = new FlowNode { Kind = "macro", Macro = "Lutar.json" };
            afterA = Reaction35("Vitória", "switch");
            afterA.Next = new FlowNode { Kind = "macro", Macro = "Coletar.json", Once = true };
            a.Next.Reactions.Add(afterA);
            b = Reaction35("Derrota", "switch");
            b.Next = new FlowNode { Kind = "macro", Macro = "Voltar.json" };
            any = Reaction35("Caiu a conexão", "switch");
            any.Everywhere = true;
            any.Next = new FlowNode { Kind = "macro", Macro = "Reconectar.json" };
            f.Reactions.Add(a);
            f.Reactions.Add(b);
            f.Reactions.Add(any);
            return f;
        }

        private static void TestPlaces36()
        {
            var boss = BossFlow35();
            var luta = boss.Reactions[1].Next;
            var wait = boss.Reactions[0].Next;
            var p = new FlowPlaces(boss, "Enel-Portal");
            Equal(2, p.Stages, "a espera contou como etapa");
            Equal("Etapa 1 · Enel-Portal", p.Title(""), "a primeira etapa");
            Equal("Etapa 2 · Luta do boss", p.Title(luta.Id), "a etapa seguinte");
            Equal("Espera depois de Desconectou", p.Title(wait.Id), "uma espera não tem número");
            Equal("", p.NumberOf(wait.Id), "a espera ganhou número");
            Equal("espera depois de Desconectou", p.Short(wait.Id), "a espera, numa frase");
            Equal("etapa 2", p.Short(luta.Id), "a etapa, numa frase");
            Equal("", p.Title("nenhum"), "um lugar que não existe");
            Assert(p.Of(wait.Id).Anywhere && p.Of(wait.Id).Watch && !p.Of(luta.Id).Anywhere, "o caminho de qualquer etapa ficou sem a marca");

            Reaction a, b, afterA, any;
            var fork = ForkFlow36(out a, out b, out afterA, out any);
            p = new FlowPlaces(fork, "Entrar");
            Equal("1", p.NumberOf(""), "a primeira");
            Equal("2A", p.NumberOf(a.Next.Id), "o primeiro lado da bifurcação");
            Equal("2B", p.NumberOf(b.Next.Id), "o outro lado");
            Equal("3A", p.NumberOf(afterA.Next.Id), "o que vem depois continua do mesmo lado");
            Equal("G1", p.NumberOf(any.Next.Id), "a etapa aberta por uma de qualquer etapa");
            // Only one side has a stage: nothing to tell apart, no letter.
            b.Next = new FlowNode { Kind = "watch" };
            p = new FlowPlaces(fork, "Entrar");
            Equal("2", p.NumberOf(a.Next.Id), "só um lado tem etapa e mesmo assim ganhou letra");
            // A wait on the way counts for nothing: the stage after it is the next.
            var after = Reaction35("Lobby", "switch");
            after.Next = new FlowNode { Kind = "macro" };
            b.Next.Reactions.Add(after);
            p = new FlowPlaces(fork, "Entrar");
            Equal("2B", p.NumberOf(after.Next.Id), "a etapa depois de uma espera pulou um número");
            Equal("Escolher o macro", p.NameOf(after.Next.Id), "uma etapa sem macro");
            // What goes under a place: the only one of a wait, else the first that leads on.
            Equal(0, FlowPlaces.Down(1, true, i => false), "a única de uma espera é o próprio caminho");
            Equal(1, FlowPlaces.Down(3, false, i => i > 0), "a primeira que leva adiante");
            Equal(-1, FlowPlaces.Down(2, true, i => false), "nenhuma leva adiante");
        }

        private static void TestReactionWords36()
        {
            var f = BossFlow35();
            Reaction gone = f.Reactions[0], boss = f.Reactions[1], prize = f.Reactions[2];
            Reaction won = boss.Next.Reactions[0], lost = boss.Next.Reactions[1], home = gone.Next.Reactions[0];
            var p = new FlowPlaces(f, "Enel-Portal");
            Equal("Só olha e avança", FlowWords.Line(boss, false, p), "leva a outro macro");
            Equal("Só olha e espera", FlowWords.Line(gone, false, p), "leva a uma espera");
            Equal("Olha e volta à etapa 1", FlowWords.Line(won, false, p), "volta");
            Equal("Só olha e recomeça", FlowWords.Line(lost, false, p), "recomeça a etapa");
            Equal("Olha e fica na etapa", FlowWords.Line(prize, false, p), "fica na etapa");
            Equal("Olha e volta à etapa 1", FlowWords.Line(home, true, p), "volta, de uma espera");
            Equal("Passa a repetir Luta do boss.", FlowWords.After(boss, "", p), "a frase de quem avança");
            Equal("Espera a próxima tela.", FlowWords.After(gone, "", p), "a frase de quem espera");
            Equal("Volta para a etapa 1, Enel-Portal.", FlowWords.After(won, boss.Next.Id, p), "a frase de quem volta");
            Equal("Luta do boss volta ao primeiro passo.", FlowWords.After(lost, boss.Next.Id, p), "a frase de quem recomeça");
            Equal("Enel-Portal segue de onde parou.", FlowWords.After(prize, "", p), "a frase de quem fica");
            Equal("Continua esperando.", FlowWords.After(prize, gone.Next.Id, p), "a mesma, numa espera");
            boss.Next.Once = true;
            boss.Next.ArriveMs = 2000;
            Equal("Espera 2 s e roda Luta do boss uma vez.", FlowWords.After(boss, "", p), "a espera ao chegar e uma vez só");
            // What it does, with its wait and its clicks.
            prize.Act = "clicks";
            Equal("Sem clique: fica de fora", FlowWords.Line(prize, false, p), "sem o clique marcado");
            Equal("incompleta", FlowWords.Brief(prize, p), "de longe, sem o clique");
            prize.Clicks.Add(new ReactionClick { X = 10, Y = 10, DelayAfterMs = 100 });
            Equal("Clica e fica na etapa", FlowWords.Line(prize, false, p), "clica");
            Equal("Clica e fica esperando", FlowWords.Line(prize, true, p), "clica, numa espera");
            Equal("Clica no ponto marcado", FlowWords.Does(prize), "um clique");
            prize.Clicks.Add(new ReactionClick { X = 20, Y = 10, DelayAfterMs = 100 });
            prize.ActDelayMs = 1500;
            Equal("Espera 1,5 s e clica em 2 pontos", FlowWords.Does(prize), "dois cliques depois de esperar");
            Equal("fica", FlowWords.Brief(prize, p), "de longe, fica");
            Equal("volta à 1", FlowWords.Brief(won, p), "de longe, volta");
            // Off, a stall and one without its photo come before what it does.
            prize.Off = true;
            Equal("Desligada", FlowWords.Line(prize, false, p), "desligada");
            Equal("desligada", FlowWords.Brief(prize, p), "de longe, desligada");
            gone.StallAfterMinutes = 7;
            Equal("Se travar 7 min", FlowWords.Line(gone, false, p), "a que recupera");
            won.Images.Clear();
            Equal("Sem foto: fica de fora", FlowWords.Line(won, false, p), "sem a foto");
        }

        private static void TestUnreached36()
        {
            var f = BossFlow35();
            Reaction gone = f.Reactions[0], boss = f.Reactions[1];
            Assert(FlowScope.Unreached(f, "") == null && FlowScope.Unreached(f, boss.Next.Id) == null && FlowScope.Unreached(f, gone.Next.Id) == null, "um lugar a que o fluxo chega foi dito inalcançável");
            var deep = Reaction35("Portal", "switch");
            deep.Next = new FlowNode { Kind = "macro", Macro = "Enel-Portal.json" };
            boss.Next.Reactions.Add(deep);
            Assert(FlowScope.Unreached(f, deep.Next.Id) == null, "a etapa 3 inteira foi dita inalcançável");
            boss.Off = true;
            Equal("O fluxo não chega aqui: Tela do chefão está desligada.", FlowScope.Unreached(f, boss.Next.Id), "a de antes desligada");
            Equal("O fluxo não chega aqui: Tela do chefão está desligada.", FlowScope.Unreached(f, deep.Next.Id), "a causa está duas etapas antes");
            boss.Off = false;
            var kept = boss.Images[0];
            boss.Images.Clear();
            Equal("O fluxo não chega aqui: Tela do chefão está incompleta.", FlowScope.Unreached(f, boss.Next.Id), "a de antes sem foto");
            boss.Images.Add(kept);
            boss.Next.Macro = "";
            Assert(FlowScope.Unreached(f, boss.Next.Id) == null, "o macro que falta na própria etapa é dito por ela, não aqui");
            Equal("O fluxo não chega aqui: falta o macro da etapa de antes.", FlowScope.Unreached(f, deep.Next.Id), "o macro que falta antes");
            boss.Next.Macro = "Luta do boss.json";
            // One of any stage that no stage looks for.
            f.MainSkipGlobals = new List<string> { gone.Id };
            boss.Next.SkipGlobals = new List<string> { gone.Id };
            deep.Next.SkipGlobals = new List<string> { gone.Id };
            Equal("O fluxo não chega aqui: nenhuma etapa olha Desconectou.", FlowScope.Unreached(f, gone.Next.Id), "uma de qualquer etapa que nenhuma olha");
        }

        private static void TestMendBacks36()
        {
            var f = new Flow { Name = "Volta", Main = "Entrar.json" };
            var a = Reaction35("A", "switch");
            a.Next = new FlowNode { Kind = "macro", Macro = "Lutar.json" };
            var b = Reaction35("B", "switch");
            b.Next = new FlowNode { Kind = "macro", Macro = "Coletar.json" };
            var back = Reaction35("Volta à luta", "back");
            back.BackTo = a.Next.Id;
            b.Next.Reactions.Add(back);
            a.Next.Reactions.Add(b);
            f.Reactions.Add(a);
            Equal(0, f.MendBacks(), "uma volta que ainda serve mudou");
            Equal(a.Next.Id, back.BackTo, "a volta que serve perdeu o destino");
            // B's way goes to the first stage: the fight is no longer behind it.
            a.Next.Reactions.Clear();
            f.Reactions.Add(b);
            Equal(1, f.MendBacks(), "a volta sem destino não foi contada");
            Assert(back.Then == "back" && back.BackTo == "", "a volta não foi para a primeira etapa: " + back.Then + "/" + back.BackTo);
            // In the first stage itself, going back to it is starting it over.
            var own = Reaction35("Perdida", "back");
            own.BackTo = "sumiu";
            f.Reactions.Add(own);
            Equal(1, f.MendBacks(), "a da primeira etapa não foi contada");
            Assert(own.Then == "restart" && own.BackTo == "", "a da primeira etapa não virou recomeçar: " + own.Then);
        }

        private static void TestBesideInRecovery36()
        {
            Reaction trigger, back;
            var f = RecoveryFlow36(out trigger, out back);
            var click = Reaction35("Fechar aviso", "continue");
            trigger.Next.Reactions.Clear();
            trigger.Next.Reactions.Add(click);
            Assert(f.AddBeside(trigger.Next.Id, back), "não entrou na espera da recuperação");
            Assert(click.Then == "continue" && click.Next == null, "a de antes ganhou uma espera sem saída");
            Equal(2, trigger.Next.Reactions.Count, "as duas não ficaram lado a lado");
            Assert(Flow.RecoveryBranchProblem(trigger) == null, "o motor não aceita a recuperação: " + Flow.RecoveryBranchProblem(trigger));
            // Out of the recovery, the line still keeps its end.
            trigger.StallAfterMinutes = 0;
            trigger.Next.Reactions.Remove(back);
            Assert(f.AddBeside(trigger.Next.Id, back), "não entrou na espera");
            Assert(click.Then == "switch" && click.Next != null && click.Next.IsWatch, "fora da recuperação a de antes não passou a esperar a próxima");
        }

        // Stuck on a screen for some minutes: it waits, and a second screen
        // says the game is back at the start.
        private static Flow RecoveryFlow36(out Reaction trigger, out Reaction back)
        {
            var f = new Flow { Name = "Recupera", Main = "Entrar.json" };
            trigger = Reaction35("Tela presa", "switch");
            trigger.StallAfterMinutes = 5;
            trigger.Next = new FlowNode { Kind = "watch" };
            back = Reaction35("Lobby inicial", "back");
            trigger.Next.Reactions.Add(back);
            f.Reactions.Add(trigger);
            return f;
        }

        private static void TestRecoveryNeeds36()
        {
            Reaction trigger, back;
            RecoveryFlow36(out trigger, out back);
            Func<Reaction, string> name = r => r.Name;
            var n = RecoveryNeeds.Of(trigger, name);
            Equal("", n.Lacks, "uma recuperação inteira");
            Equal("Lobby inicial", string.Join(",", n.Starts.ToArray()), "a tela do começo");
            Equal(0, n.Ways.Count, "não há telas no caminho");
            // The start's screen comes last to be shown: without it, that is what it lacks.
            trigger.Next.Reactions.Clear();
            Equal("falta mostrar a tela do começo", RecoveryNeeds.Of(trigger, name).Lacks, "sem a tela do começo");
            var close = Reaction35("Fechar aviso", "continue");
            trigger.Next.Reactions.Add(close);
            n = RecoveryNeeds.Of(trigger, name);
            Equal("falta mostrar a tela do começo", n.Lacks, "só com telas do caminho");
            Equal("Fechar aviso", string.Join(",", n.Ways.ToArray()), "a tela que ele fecha no caminho");
            trigger.Next.Reactions.Add(back);
            Equal("", RecoveryNeeds.Of(trigger, name).Lacks, "com as duas");
            // The start cannot be the screen it is stuck on.
            var same = Reaction35("Igual", "back");
            same.Images.Clear();
            same.Images.Add(trigger.Images[0]);
            trigger.Next.Reactions[1] = same;
            n = RecoveryNeeds.Of(trigger, name);
            Assert(n.SameScreen, "não viu que é a mesma tela");
            Equal("a tela do começo é igual à tela presa", n.Lacks, "a mesma tela");
            trigger.Next.Reactions[1] = back;
            // One the engine refuses there, by name.
            close.Act = "macro";
            close.Macro = "Luta do boss.json";
            Equal("Fechar aviso não serve para a recuperação", RecoveryNeeds.Of(trigger, name).Lacks, "uma que roda macro");
            close.Act = "none";
            // One that clicks, or that does not wait, is of another sort.
            trigger.Act = "clicks";
            n = RecoveryNeeds.Of(trigger, name);
            Assert(!n.Fits && n.Lacks == "ela precisa só olhar e esperar a próxima tela", "uma que clica: " + n.Lacks);
            trigger.Act = "none";
            trigger.Images.Clear();
            Equal("falta a foto da tela em que ele trava", RecoveryNeeds.Of(trigger, name).Lacks, "sem a foto");
        }

        private static void TestStopWords36()
        {
            Equal("Janela do jogo fechou", StripWords.Stopped("Parado: janela do jogo fechou"), "uma causa do macro");
            Equal("Limite de recuperações atingido", StripWords.Stopped("Fluxo parado: limite de recuperações atingido"), "uma causa do fluxo");
            Equal("Tela parada", StripWords.Stopped("Tela parada"), "uma causa sem cabeça");
            Equal("Parou sozinho", StripWords.Stopped(""), "sem causa");
            var t = new FlowRunTrack(PortalFlow358(""), "f", "inicio", 2);
            t.Stack(-1);
            var r = t.Finish("Fluxo parado: limite de recuperações atingido", "Vi a tela presa três vezes.", TimeSpan.FromSeconds(75), false);
            Assert(r.Problem, "o motor parou o fluxo e não foi dito como problema");
            Equal("O fluxo parou sozinho em inicio, após 1 min 15 s. Limite de recuperações atingido. Vi a tela presa três vezes.", r.Said, "o fim, inteiro");
            Equal("Parou sozinho: limite de recuperações atingido.", r.SaidBriefly, "o fim, curto");
            Equal("Limite de recuperações atingido · parou em inicio", LineSaid358(r), "o fim, na faixa");
            // A reaction with that very name that did not act is not the cause.
            var t2 = new FlowRunTrack(PortalFlow358(""), "f", "inicio", 2);
            t2.Stack(-1);
            t2.Acted(new FlowRunReaction { Id = "x", Name = "Outra", Then = "continue", DoSay = "nada" }, Environment.TickCount);
            Assert(t2.Finish("Fluxo parado: resposta inválida", "", TimeSpan.FromSeconds(5), false).Problem, "outra reação agiu e o problema virou um fim comum");
        }

        private static void TestStripWords36()
        {
            Equal("Começa em 3 s", StripWords.Count("Começa em 3..."), "a contagem");
            Equal("Preparando", StripWords.Count("Preparando..."), "sem número");
            Equal("Toca dentro do BlueStacks · o mouse fica livre", StripWords.Starting(false, false).ToString(), "no emulador");
            Equal("Clique no jogo e solte o mouse", StripWords.Starting(true, false).ToString(), "na tela do PC");
            Equal("Deixe o mouse onde ele vai clicar", StripWords.Starting(true, true).ToString(), "um autoclique");
            Equal("Pausado: o Roblox saiu da frente · volte ao jogo", StripWords.Paused("Pausado: Roblox saiu da frente", "Roblox").ToString(), "o jogo perdeu a frente");
            Equal("Pausado: o BlueStacks minimizado · abra a janela do jogo", StripWords.Paused("Pausado: BlueStacks minimizado", "BlueStacks").ToString(), "o emulador minimizado");
            Equal("Pausado: janela se ajustando · continua quando ela parar", StripWords.Paused("Pausado: janela se ajustando", "Roblox").ToString(), "a janela mudando");
            Equal("Pausado", StripWords.Paused("Pausado", "").ToString(), "sem causa");
        }

        private static void TestNodeSaid36()
        {
            Equal("A espera", FlowsPage.NodeSaid(new FlowNode { Kind = "watch" }), "uma espera");
            Equal("A etapa sem macro", FlowsPage.NodeSaid(new FlowNode { Kind = "macro" }), "uma etapa sem macro");
            Equal("O Luta do boss", FlowsPage.NodeSaid(new FlowNode { Kind = "macro", Macro = "Luta do boss.json" }), "uma etapa");
        }

        // ---- a macro's steps ----

        private static Step Click36(int x, int y, int wait) { return new Step { X = x, Y = y, X2 = x, Y2 = y, DelayAfterMs = wait }; }

        private static void TestStepTimes36()
        {
            var m = ClientMacro("Tempos", 0);
            m.Steps.Add(Click36(0, 0, 1000));
            m.Steps.Add(Click36(320, 180, 500));
            m.Steps.Add(Click36(639, 359, 0));
            var s = new StepScene(m);
            Equal(3, s.Count, "os passos");
            Equal((long)0, s.Starts[0], "o primeiro começa no zero");
            Equal(1000, s.Waits[0], "a pausa do primeiro");
            Equal(s.Starts[1], s.EndOf(0), "um termina onde o outro começa");
            Equal(s.Total, s.EndOf(2), "o último termina com a volta");
            Assert(Math.Abs(s.Total - m.CycleMs(m.Speed)) <= 1, "a soma dos passos (" + s.Total + ") não é a volta do macro (" + m.CycleMs(m.Speed) + ")");
            Equal(0, s.StepAt(0), "no começo");
            Equal(1, s.StepAt(s.Starts[1]), "no instante em que o segundo começa");
            Equal(2, s.StepAt(s.Total + 5000), "depois do fim");
            // Twice as fast: the pauses are half, the actions the same.
            m.Speed = 2;
            var fast = new StepScene(m);
            Equal(500, fast.Waits[0], "a pausa a 2x");
            Assert(Math.Abs(fast.Total - m.CycleMs(2)) <= 1, "a volta a 2x (" + fast.Total + " e " + m.CycleMs(2) + ")");
            // An empty macro has a lap of nothing.
            var none = new StepScene(new Macro());
            Assert(none.Count == 0 && none.Total == 0 && none.Sorts() == "" && none.NextPlace(-1, 1) == -1, "um macro vazio");
        }

        private static void TestStepNames36()
        {
            var m = ClientMacro("Nomes", 0);
            m.Steps.Add(Click36(10, 10, 500));
            m.Steps.Add(new Step { KindValue = StepKind.Swipe, X = 10, Y = 10, X2 = 200, Y2 = 10, DurationMs = 400, DelayAfterMs = 0 });
            m.Steps.Add(new Step { KindValue = StepKind.Hold, X = 30, Y = 10, X2 = 30, Y2 = 10, DurationMs = 1200, DelayAfterMs = 0 });
            var s = new StepScene(m);
            Equal("Clica", s.Name(0), "um clique");
            Equal("Passo 1 de 3 · depois espera 0,5 s", s.Line(0), "a linha do clique");
            Equal("Arrasta com o botão esquerdo, em 0,4 s", s.Name(1), "um arrasto");
            Equal("Passo 2 de 3 · e já vai para o próximo", s.Line(1), "sem pausa");
            Equal("Segura o clique por 1,2 s", s.Name(2), "um clique segurado");
            Equal("Passo 3 de 3 · no fim da volta, começa outra", s.Line(2), "o último");
            Assert(s.Drags(1) && !s.Drags(0) && s.Holds(2) && !s.Holds(1), "arrasto e segurado trocados");
            Equal("2 cliques e 1 arrasto", s.Sorts(), "o resumo");
            // In the emulator, a finger.
            m.Target = "emulator";
            s = new StepScene(m);
            Equal("Toca", s.Name(0), "um toque");
            Equal("Arrasta o dedo, em 0,4 s", s.Name(1), "um arrasto no emulador");
            Equal("Segura o toque por 1,2 s", s.Name(2), "um toque segurado");
            Equal("2 toques e 1 arrasto", s.Sorts(), "o resumo no emulador");
            // Keys: one held while a click happens counts once, and says for how long.
            m = ClientMacro("Teclas", 0);
            m.Steps.Add(new Step { KindValue = StepKind.Down, KeyVk = 0x57, KeyScan = 0x11, KeyName = "W", DelayAfterMs = 700 });
            m.Steps.Add(Click36(10, 10, 500));
            m.Steps.Add(new Step { KindValue = StepKind.Up, KeyVk = 0x57, KeyScan = 0x11, KeyName = "W", DelayAfterMs = 100 });
            m.Steps.Add(new Step { KindValue = StepKind.Tap, KeyVk = 0x20, KeyScan = 0x39, KeyName = "Espaço", DelayAfterMs = 0 });
            m.Speed = 5;
            s = new StepScene(m);
            Equal("Segura a tecla W por 1,2 s", s.Name(0), "uma tecla segurada enquanto clica (no tempo gravado, mesmo a 5x)");
            Equal("Solta a tecla W", s.Name(2), "a tecla solta");
            Equal("Aperta a tecla Espaço", s.Name(3), "uma tecla apertada");
            Equal("1 clique e 2 teclas", s.Sorts(), "o resumo com teclas");
            Assert(!s.HasPlace(0) && s.HasPlace(1) && s.NextPlace(1, 1) == -1 && s.NextPlace(3, -1) == 1, "uma tecla ganhou lugar na foto");
            Equal(StepSort.Key, s.SortOf(0), "a cor de uma tecla");
            // One that looks for its button.
            m = ClientMacro("Procura", 1);
            m.Steps[0].Find = new StepFind { WaitMs = 3000, Else = "skip" };
            s = new StepScene(m);
            Equal("Procura a imagem e clica nela", s.Name(0), "uma imagem procurada");
            Equal("Passo 1 de 1 · se não achar em 3 s, pula este passo", s.Line(0), "o que faz quando não acha");
            Equal(StepSort.Look, s.SortOf(0), "a cor de uma imagem procurada");
            Equal("1 imagem procurada", s.Sorts(), "o resumo de uma só");
        }

        private static void TestStepArea36()
        {
            // The game's window as recorded, wherever it was on the screen.
            var m = ClientMacro("Área", 0);
            m.WindowLeft = 100; m.WindowTop = 50;
            m.Steps.Add(Click36(100 + 320, 50 + 180, 0));
            var at = new StepScene(m).PlaceOf(0);
            Assert(Math.Abs(at.X - 0.5f) < 0.01f && Math.Abs(at.Y - 0.5f) < 0.01f, "o meio da janela não ficou no meio: " + at);
            Assert(Math.Abs(new StepScene(m).Aspect - 640f / 360f) < 0.01f, "a forma da janela gravada mudou");
            // The whole screen, when no window is kept.
            var screen = StepsMacro("Tela", "desktop");
            at = new StepScene(screen).PlaceOf(0);
            Assert(Math.Abs(at.X - 100.5f / 1366f) < 0.002f && Math.Abs(at.Y - 200.5f / 768f) < 0.002f, "na tela inteira: " + at);
            // A monitor to the left: the picture grows to hold it, nothing is pinned to an edge.
            screen.Steps.Add(Click36(-900, 300, 0));
            var wide = new StepScene(screen);
            at = wide.PlaceOf(5);
            Assert(at.X > 0.01f && at.X < wide.PlaceOf(0).X, "o clique do outro monitor ficou na borda: " + at);
            // Nothing known: as far as the clicks go, in the shape of a screen.
            screen.Resolution = "";
            wide = new StepScene(screen);
            Assert(wide.Aspect > 1.5f, "sem tamanho guardado, a forma é " + wide.Aspect);
            for (int i = 0; i < wide.Count; i++)
            {
                at = wide.PlaceOf(i);
                Assert(at.X > 0 && at.X < 1 && at.Y > 0 && at.Y < 1, "o passo " + (i + 1) + " saiu da foto: " + at);
            }
        }

        private static void TestTimeWords36()
        {
            Equal("0 s", StepScene.Time(0), "nada");
            Equal("0,05 s", StepScene.Time(50), "um instante");
            Equal("0,5 s", StepScene.Time(500), "meio segundo");
            Equal("13,1 s", StepScene.Time(13100), "alguns segundos");
            Equal("1 min", StepScene.Time(59600), "quase um minuto não vira 60 s");
            Equal("1 min 54 s", StepScene.Time(114000), "minutos e segundos");
            Equal("1 h", StepScene.Time(3590000), "quase uma hora não vira 60 min");
            Equal("1 h 2 min", StepScene.Time(3720000), "horas e minutos");
            Equal("2,5 s", StepScene.Lap(2500), "uma volta curta");
            Equal("13 s", StepScene.Lap(13100), "uma volta sem decimais");
            Equal("60 min", RunMinutes36(60), "uma hora nos minutos do macro");
            var one = ClientMacro("Um", 1);
            StringContains(StepScene.Facts(one), "1 passo, ", "o resumo no singular");
            Equal("1 min 5 s", FlowRunTrack.Spent(TimeSpan.FromSeconds(65)), "o tempo de um fluxo");
            Equal("1 h", FlowRunTrack.Spent(TimeSpan.FromMinutes(60)), "uma hora de fluxo");
            Equal("1,5 s", FlowRunTrack.Seconds(1400), "o que falta, para cima");
        }

        // The minutes a macro runs, as the summary says them.
        private static string RunMinutes36(int minutes)
        {
            var m = ClientMacro("Minutos", 1);
            m.LoopMode = "time";
            m.MaxMinutes = minutes;
            string said = MainForm.SummaryText(m, true);
            int at = said.LastIndexOf("por ", StringComparison.Ordinal);
            return at < 0 ? said : said.Substring(at + 4);
        }
    }
}
