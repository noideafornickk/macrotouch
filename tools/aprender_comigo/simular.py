"""Relatório retrospectivo das partidas locais. Sem acesso ao jogo ou ao executor."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import re
import secrets
import sys

from gravacao import exigir, ler
from inicio import ritmos
from estrategias import observar_defesa
from experimento import experimentar
from formacao import confirmar_formacao
from numeros import LeitorNumeros
from paineis import LeitorPaineis
from visao import LeitorSinais, _abrir, jpeg_conferido, ler_jpeg
from relatar import descrever


AQUI = Path(__file__).resolve().parent
REPO = AQUI.parents[1]
LIMITE_GALERIA = 12 << 20


def perfil(sessoes):
    """Três tomadas fornecem os recortes. Reusar uma rodada não prova generalização."""
    exigir(len(sessoes) >= 3, "Indique as três gravações de referência em ordem.")
    exigir(len({s["sessao"] for s in sessoes}) == len(sessoes), "Uma sessão aparece duas vezes.")
    for s in sessoes:
        exigir((s["largura"], s["altura"]) == (1366, 705)
               and s["processo"] == sessoes[0]["processo"],
               "O perfil exige a mesma janela do jogo em 1366 × 705.")
        exigir(not s["descartadas"], "O índice indica descartes. A cobertura precisa de revisão.")
    fontes = [s["fotos"] for s in sessoes[:3]]
    exigir([len(f) for f in fontes] == [314, 309, 404],
           "Confira a ordem e a integridade das três referências.")
    sinais, paineis = LeitorSinais(fontes[0]), LeitorPaineis(*fontes)
    for fotos, n, chave, esperado in (
        (fontes[0], 32, "unidade", "star"),
        (fontes[1], 125, "unidade", "bronze"),
        (fontes[1], 127, "bronze_max", True),
        (fontes[2], 174, "duas_max", True),
    ):
        img = _abrir(fotos[n - 1])
        exigir(img is not None, f"Referência ausente ({chave}, foto {n}).")
        with img:
            exigir(paineis.ler(img)[chave] == esperado,
                   f"Referência dos painéis incompatível ({chave}, foto {n}).")
    return sinais, paineis, LeitorNumeros(fontes[0])


def ler_cenas(fotos, leitores):
    """Uma decodificação por foto durante a simulação. Não retém bitmaps da partida."""
    cenas = []
    identidade = hashlib.sha256()
    ultima = None
    for foto in fotos:
        cena = dict(n=foto["n"], t=foto["t"], notas={}, quebra=foto.get("quebra", False))
        dados = ler_jpeg(foto)
        imagem = _abrir(foto, dados) if dados else None
        if imagem is not None:
            with imagem:
                cena["notas"] = leitores[0].ler(imagem)
                cena.update(leitores[1].ler(imagem))
                cena.update(leitores[2].ler(imagem))
            foto["assinatura"] = hashlib.sha256(dados).digest()
            cena["repetida"] = foto["assinatura"] == ultima
            if foto["assinatura"] != ultima:
                ultima = foto["assinatura"]
                identidade.update(ultima)
        cenas.append(cena)
    exigir(any(q["notas"] for q in cenas), "Nenhuma imagem disponível nesta sessão.")
    confirmar_formacao(cenas)
    return cenas, identidade.digest()


def galeria(resumo, fotos):
    imagens = {}
    total = 0
    for etapa in [*resumo["etapas"], resumo.get("experimento", {"evidencias": []})]:
        for prova in etapa["evidencias"]:
            n = prova["foto"]
            if n in imagens:
                continue
            foto = fotos[n-1]
            jpg = jpeg_conferido(foto)
            if not jpg or total + len(jpg) > LIMITE_GALERIA:
                continue
            imagens[n] = base64.b64encode(jpg).decode("ascii")
            total += len(jpg)
    return imagens


def compilar(arquivos, incluir_fotos=False, trecho_curto=False):
    exigir(not trecho_curto or len(arquivos) == 4,
           "O trecho curto exige uma gravação de comparação além das três referências.")
    sessoes = [ler(p) for p in arquivos]
    leitores = perfil(sessoes)
    relatorio = dict(formato="aprendizado.percursos", versao=1, executavel=False, sessoes=[])
    galerias, assinaturas = [], set()
    for i, sessao in enumerate(sessoes):
        cenas, assinatura = ler_cenas(sessao["fotos"], leitores)
        exigir(assinatura not in assinaturas, "A mesma série de imagens foi fornecida duas vezes.")
        assinaturas.add(assinatura)
        # As duas leituras visuais não recebem os comandos da pessoa.
        defesa = observar_defesa(cenas)
        originais = bool(sessao["relogio"].get("originais"))
        abertura, ritmos_compra = ritmos(cenas, sessao["acoes"], originais)
        resumo = descrever(i + 1, sessao, cenas, abertura, ritmos_compra, defesa)
        curto = trecho_curto and i == 3
        if curto:
            resumo["papel"] = "Trecho curto"
            resumo["alertas"].insert(0, "Em Deslocamento, a primeira vitória do trecho é analisada à parte. "
                                     "O percurso só começa na votação seguinte.")
        resumo["experimento"] = experimentar(sessao, cenas, defesa, trecho_curto=curto)
        relatorio["sessoes"].append(resumo)
        galerias.append(galeria(resumo, sessao["fotos"]) if incluir_fotos else {})
    return relatorio, galerias


def html(relatorio, galerias):
    def dados(valor):
        return json.dumps(valor, allow_nan=False, separators=(",", ":")).replace("<", "\\u003c")

    campos = dict(TEMA=(AQUI / "relatorio.css").read_text(encoding="utf8"),
                  LOGICA=(AQUI / "relatorio.js").read_text(encoding="utf8"),
                  NONCE=secrets.token_urlsafe(24), DADOS=dados(relatorio), FOTOS=dados(galerias))
    base = (AQUI / "relatorio.html").read_text(encoding="utf8")
    return re.sub(r"@@([A-Z]+)@@", lambda m: campos[m[1]], base)


def salvar(destino, relatorio, galerias):
    """Saída em pasta nova. Nem fotos, nem horários são versionados no projeto."""
    destino = destino.resolve()
    exigir(REPO != destino and REPO not in destino.parents
           and not any((p / ".git").exists() for p in destino.parents),
           "Use uma pasta fora dos repositórios.")
    exigir(destino.parent.is_dir(), "A pasta mãe da saída precisa existir.")
    doc = html(relatorio, galerias)
    texto = json.dumps(relatorio, ensure_ascii=False, allow_nan=False, indent=2)
    destino.mkdir()
    for nome, conteudo in (("simulacao.json", texto), ("partidas.html", doc)):
        with (destino / nome).open("x", encoding="utf8", newline="\n") as saida:
            saida.write(conteudo)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("referencias", type=Path, nargs=3, help="Macros das três sessões de calibração em ordem.")
    parser.add_argument("--avaliar", type=Path, help="Outra sessão do mesmo mapa para comparação.")
    parser.add_argument("--trecho-curto", action="store_true",
                        help="Usar a primeira vitória de --avaliar quando o trecho começa perto do resultado.")
    parser.add_argument("--saida", required=True, type=Path, help="Pasta nova fora do projeto.")
    parser.add_argument("--com-fotos", action="store_true", help="Incluir imagens pessoais no HTML local.")
    args = parser.parse_args()
    arquivos = args.referencias + ([args.avaliar] if args.avaliar else [])
    exigir(not args.saida.exists(), "Essa saída já existe. Use uma pasta nova.")
    relatorio, galerias = compilar(arquivos, args.com_fotos, args.trecho_curto)
    salvar(args.saida, relatorio, galerias)
    for s in relatorio["sessoes"]:
        print(s["titulo"], s["estrategia"], s["fotos"], "fotos.", s["ritmos"][0]["resumo"])


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, RecursionError) as erro:
        sys.exit(f"Simulação interrompida. {erro}")
