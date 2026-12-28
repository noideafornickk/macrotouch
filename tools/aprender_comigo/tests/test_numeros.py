"""Casos sintéticos sem depender de imagens ou macros do usuário."""

import unittest
from unittest.mock import patch

from PIL import Image

from numeros import LeitorNumeros, _linha, _partes, _proximo, _valor


class NumerosTest(unittest.TestCase):
    def test_sem_calibracao_ou_sem_imagem_nao_inventa_zero(self):
        leitor = LeitorNumeros([])
        for foto in (None, Image.new("RGB", (1366, 705)), Image.new("RGB", (100, 100)),
                     Image.new("L", (1366, 705))):
            self.assertEqual(leitor.ler(foto),
                             dict(saldo=None, onda=None, nivel=None))

    def test_preco_precisa_ter_grupos_completos(self):
        for texto, valor in (("0", 0), ("42", 42), ("40,000", 40000), ("1,234,567", 1234567)):
            self.assertEqual(_valor(texto), valor)
        for texto in ("", "000", "0,000", "40000", "40,00", ",123", "1,2,345", "123,", "-42"):
            self.assertIsNone(_valor(texto))

    def test_exemplos_repetidos_nao_vencem_empate_entre_classes(self):
        classes = [(1, 0b0011), (1, 0b0011), (2, 0b1100)]
        self.assertEqual(_proximo(0b0010, classes, 1, 2), 1)
        self.assertIsNone(_proximo(0b0101, classes, 2, 1))
        self.assertIsNone(_proximo(0b0010, classes, 1, 3))
        self.assertIsNone(_proximo(0b0010, classes, 0, 1))

    def test_nao_aceita_uma_onda_isolada_como_calibracao(self):
        foto = {"n": 28}
        with patch("numeros._abrir", return_value=Image.new("RGB", (1366, 705))), \
                patch("numeros._onda", return_value=(1 << 80) - 1):
            leitor = LeitorNumeros([foto])
            self.assertIsNone(leitor.ler(Image.new("RGB", (1366, 705)))["onda"])

    def test_projecoes_encostadas_sao_duas_leituras_independentes(self):
        icone = (502, 7, Image.new("L", (45, 27), 255))
        dupla = (567, 7, Image.new("L", (34, 27), 255))
        with patch("numeros._partes", return_value=[icone, dupla]):
            self.assertEqual(len(_linha(None, 595)[1]), 2)
        # Um fragmento na posição do último dígito invalida toda a linha.
        sobra = (608, 7, Image.new("L", (5, 20), 255))
        with patch("numeros._partes", return_value=[icone, dupla, sobra]):
            self.assertIsNone(_linha(None, 595))

    def test_gramado_nao_funde_dois_digitos_do_saldo(self):
        img = Image.new("RGB", (1366, 705), (28, 165, 40))
        for x in (540, 560):
            img.paste((120, 215, 44), (x, 582, x + 16, 609))
        self.assertEqual([x for x, _, _ in _partes(img, 595)], [540, 560])

    def test_duas_linhas_de_saldo_sao_ambiguas(self):
        leitor = LeitorNumeros([])
        leitor.digitos = [("1", 1)]
        with patch.object(leitor, "_saldo", side_effect=[500, 0, None]):
            dados = leitor.ler(Image.new("RGB", (1366, 705)))
            self.assertIsNone(dados["saldo"])


if __name__ == "__main__":
    unittest.main()
