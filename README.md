# Faixa

Editor de GC e gerador de caracteres para quem trabalha com vMix e já brigou com o GT Title Designer.

![Uma manchete dando lugar a outra sem sair do ar](docs/troca-no-ar.gif)

O GT resolve bem o básico. O problema aparece quando você quer uma tarja que cresce junto com o nome, um texto entrando letra por letra ou uma manchete virando outra sem piscar. Aí começa a gambiarra: um título para nome curto, outro para nome comprido, um `.mov` renderizado no After só por causa de uma barrinha.

O Faixa existe para acabar com essa parte. Você desenha o GC, anima com keyframes e opera ao vivo no mesmo programa. O sinal vai para o vMix por NDI, já com transparência.

![Editor com uma manchete aberta](docs/editor.png)

## O que dá para fazer nele

### A tarja acompanha o texto

Diga que o retângulo segue o texto, escolha a folga dos lados e pronto. Trocou "Ana Sá" por "Maria Aparecida dos Santos Albuquerque", a tarja se vira.

![O mesmo GC com nomes de três tamanhos](docs/nomes.png)

Dá para pôr largura mínima e máxima. Para nome que não cabe de jeito nenhum, mande o texto espremer em vez de vazar. Um objeto também pode seguir vários ao mesmo tempo, ou ficar grudado na ponta de outro enquanto ele se mexe.

![Opções de Seguir camada na aba Formato](docs/seguir.png)

### Keyframe de verdade

Posição, escala, rotação, opacidade, revelar, chanfro e traço. Cada propriedade tem a própria linha, e a entrada e a saída são separadas. Se você já mexeu no After, vai se achar rápido.

![Linha do tempo com keyframes](docs/animacoes.png)

`Shift+F3` abre o gráfico, para acertar a curva puxando as alças.

![Gráfico de movimento](docs/grafico.png)

### Texto por letra, palavra ou linha

Você escolhe o efeito, a ordem e quantas letras ficam em transição ao mesmo tempo. Na linha do tempo vira uma barra: arraste para mudar o começo, puxe a ponta para mudar a duração.

![Nome entrando letra por letra](docs/letras.png)

### Trocar o texto com o GC no ar

É a animação do GIF lá de cima. São duas etapas: o texto antigo sai, o novo entra. Você anima cada uma como quiser, e o painel toca sozinho quando alguém muda o campo.

![Etapa de troca de dados no editor](docs/troca.png)

### E mais

- Máscara: qualquer forma recorta texto, foto ou outra forma.
- Relógio e data que andam sozinhos dentro do título.
- QR Code com cor, margem e canto ajustáveis. O link pode ser trocado ao vivo.
- Sequência de imagens e `.mov` com transparência, dentro do título ou direto no painel.
- Contorno que se desenha, como o Trim Paths.
- Abre e exporta `.gtzip`.

## O painel ao vivo

Faz o papel do UTC. Cada GC vira um controle com botão de entrar e sair e os campos de texto do lado. Você arruma do jeito que preferir, em quantas páginas precisar.

![Painel ao vivo montado para um telejornal](docs/ao-vivo.png)

Na foto, a coluna do lado de cada GC é uma **lista**: as manchetes e os nomes do jornal ficam prontos, é só clicar. Além dela tem placar, cronômetro, botão com sequência de ações (inclusive comandos para o vMix), tecla de atalho por controle e leitura de planilha: CSV, XLSX, JSON, XML ou Google Sheets.

Duas opções que fazem falta no meio de um jornal:

- **Ao ativar, desativar:** o nome entra e a manchete sai sozinha, com a animação dela.
- **Ordem no ar:** arraste os títulos na lista para decidir quem fica na frente.

### Saídas

| Saída | Para quê |
|---|---|
| NDI | vMix, OBS ou qualquer coisa que receba NDI. Vai com transparência, a até 60 quadros por segundo. |
| HDMI | Mesas de corte tipo ATEM, sem placa DeckLink. Dois cabos (imagem e recorte) ou um só com fundo verde ou azul. |

A saída HDMI passou nos testes aqui, mas **ainda não foi ligada numa ATEM de verdade**. Se você tiver uma e quiser testar, conta como foi numa issue.

## NDI ou GTZIP?

Use NDI sempre que puder. O formato do GT não tem lugar para guardar boa parte do que o Faixa faz, então na exportação para `.gtzip` algumas coisas mudam:

| No Faixa | No `.gtzip` |
|---|---|
| Letra por letra | Vira um fade simples |
| Vários keyframes na mesma propriedade | Viram um movimento só |
| Curva personalizada | Vira a curva do vMix mais parecida |
| Chanfro animado e contorno que se desenha | Fica só a forma final |
| Largura mínima e máxima da tarja | O vMix ignora quando o texto muda |
| Relógio | Fica parado |
| Cor, margem e canto do QR Code | Volta para preto no branco |
| `.mov` | Vira uma sequência de PNG |

Não precisa decorar. O Faixa avisa na hora de exportar o que vai se perder naquele título. Mesmo assim, abra o arquivo no vMix e confira antes de ir ao ar.

## Rodando

Você precisa de Windows 10 ou 11 (64 bits) e do [SDK do .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0). Para a saída NDI, instale também o [NDI Tools](https://ndi.video/tools/).

```powershell
git clone https://github.com/konnyoung/faixa.git
cd faixa
dotnet run --project Faixa -c Release
```

Para gerar um instalador que funciona em computador sem .NET:

```powershell
powershell -ExecutionPolicy Bypass -File Instalador\montar.ps1
```

O programa abre em português ou inglês, conforme o idioma do Windows.

Alguns `.mov` (ProRes, por exemplo) precisam do ffmpeg. O Faixa usa o que vem com o vMix, se achar, ou o que estiver no PATH. O som do vídeo não sai.

## Seu primeiro GC

1. Em **Arquivo**, escolha **Novo: tarja que segue o texto**. Ele já vem animado, bom para fuçar.
2. Dê dois cliques no nome e escreva outro. A tarja muda junto.
3. Abra **Animações** e aperte espaço para ver a entrada.
4. Clique em **Levar ao vivo**. O Faixa salva o título e o coloca no painel.
5. Clique em **Ligar NDI** e, no vMix, adicione uma entrada NDI. A fonte se chama **Faixa GC**.
6. Aperte **Entrar**.

Atalhos que economizam tempo no editor:

| Tecla | O que faz |
|---|---|
| `Espaço` | Toca a animação |
| `F2` | Edita o texto selecionado |
| `J` e `K` | Pula entre os keyframes |
| `U` | Mostra só as propriedades animadas |
| `F9` | Suaviza os keyframes selecionados |
| `Shift+F3` | Abre e fecha o gráfico |
| `Ctrl+E` | Exporta para o vMix |

`J`, `K`, `U`, `F9` e `Shift+F3` funcionam com a aba Animações aberta.

## Arquivos

- `.faixa` é o projeto do título. Guarde sempre este, porque é o único que preserva tudo.
- `.faixashow` é o painel ao vivo, com os controles, as listas e os textos digitados.
- `.gtzip` é a versão para o vMix.

## Achou um problema?

Abra uma [issue](https://github.com/konnyoung/faixa/issues). Se der, mande junto o `.faixa` e diga o que estava fazendo. Um print já ajuda bastante.

---

Os GCs das imagens são do Praça Pack, um pacote feito no Faixa que recria o visual dos telejornais locais da Globo. Ele aparece aqui só como demonstração e não vem no repositório. Nomes e manchetes são inventados. As marcas são dos seus donos, e o Faixa não tem ligação com a Globo, a vMix nem a NDI.
