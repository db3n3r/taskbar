<div align="center">

# Barra de tarefas do Windows 10 no Windows 11

Troca a barra do Windows 11 por uma com a aparência e o comportamento da do Windows 10.<br>
É um único `.exe`: não precisa instalar nada, e a barra original volta quando você sai.

[![Versão](https://img.shields.io/github/v/release/db3n3r/taskbar?label=vers%C3%A3o&color=0078D4)](https://github.com/db3n3r/taskbar/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/db3n3r/taskbar/total?label=downloads&color=0078D4)](https://github.com/db3n3r/taskbar/releases)
![Windows 11 de 64 bits](https://img.shields.io/badge/Windows%2011-64%20bits-0078D4)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)

[**Baixar**](https://github.com/db3n3r/taskbar/releases/latest/download/Win10TaskbarOverlay.exe) ·
[Recursos](#recursos) ·
[Personalizar](#personalizar) ·
[Limitações](#limitações) ·
[Compilar](#compilar)

<img src="docs/tela.png" alt="Área de trabalho do Windows 11 com a barra do Windows 10 e o calendário aberto">

</div>

**Antes**, a barra do Windows 11:

![Barra original do Windows 11, com os ícones no centro](docs/antes.png)

**Depois**, com este programa aberto:

![Barra no estilo do Windows 10, com os ícones à esquerda e a caixa de pesquisa](docs/depois.png)

## Baixar e usar

1. Baixe o [**Win10TaskbarOverlay.exe**](https://github.com/db3n3r/taskbar/releases/latest/download/Win10TaskbarOverlay.exe). São cerca de 140 MB, porque o .NET já vai dentro dele.
2. Guarde em uma pasta só dele, como `Documentos\Barra`. Evite `Arquivos de Programas`: o programa grava as configurações ao lado do `.exe`, e ali o Windows não permite.
3. Abra o arquivo.

Para sair, clique com o botão direito na barra e escolha **Sair e voltar à barra do Windows 11**.

> [!NOTE]
> O `.exe` não tem assinatura digital, então o Windows pode mostrar o aviso "O Windows protegeu o computador". Para abrir, clique em **Mais informações** e em **Executar assim mesmo**.
> Se o Controle Inteligente de Aplicativos estiver ligado, ele pode bloquear o programa, e [o Windows não deixa liberar só um aplicativo](https://support.microsoft.com/windows/smart-app-control-faq-285ea03d-fa88-4d56-882e-6698afdb7003).

- **Requisitos:** Windows 11 de 64 bits (x64). Testado nas compilações 26100 (24H2) e 26300.
- **Abrir junto com o Windows:** pressione <kbd>Win</kbd>+<kbd>R</kbd>, digite `shell:startup` e coloque na pasta que abrir um atalho para o `.exe`.
- **Atualizar:** saia da barra e troque o `.exe` pelo novo. Suas configurações ficam no `settings.json`, na mesma pasta.
- **Remover:** saia da barra e apague a pasta dela. Se quiser, apague também `%TEMP%\.net\Win10TaskbarOverlay`, onde o .NET guarda algumas bibliotecas.

## Recursos

- **Aplicativos fixados e janelas abertas**, com miniaturas ao passar o mouse e destaque laranja em quem pede atenção. O clique do meio abre outra janela do aplicativo.
- **Bandeja do sistema** com os ícones dos programas, os menus deles e a seta de ícones ocultos. Quem fica sempre visível segue a escolha feita nas configurações do Windows.
- **Relógio com calendário**, volume (a roda do mouse também ajusta), rede, notificações e "mostrar área de trabalho" no canto direito.
- **Iniciar, pesquisa e Visão de Tarefas** no lugar em que ficavam no Windows 10.
- **Espaço reservado de verdade:** janelas maximizadas terminam onde a barra começa, e aplicativos em tela cheia passam por cima dela.
- **Cor de destaque do Windows** nos botões e no calendário.
- **Volta automática:** se o programa for encerrado à força, a barra do Windows 11 reaparece sozinha.

![Miniaturas de duas janelas abertas sobre a barra](docs/miniaturas.png)

## Personalizar

Clique com o botão direito na barra e escolha **Configurações da barra de tarefas**. As mudanças aparecem na hora.

<img src="docs/configuracoes.png" width="440" alt="Janela de configurações com tamanho, cor e itens da barra">

| Ajuste | Opções |
| --- | --- |
| Tamanhos do Windows 10 | Pequeno (barra de 30, ícones de 16) ou Normal (barra de 40, ícones de 24) |
| Altura da barra | 24 a 64 |
| Tamanho dos ícones | 16 a 48 |
| Espaço ao lado dos ícones | 2 a 20 |
| Largura dos botões com nome | 80 a 300 |
| Combinar janelas do mesmo app | Sempre, se faltar espaço ou nunca |
| Cor da barra | Cinco cores prontas ou qualquer outra |
| Transparência | 0% a 100% |
| Pesquisar | Oculto, ícone ou caixa |
| Itens que podem ser escondidos | Visão de Tarefas, rede, volume, relógio, data e notificações |

As medidas são em pixels na escala de 100%. Alguns exemplos:

![Três variações: barra pequena com nomes nos botões, barra azul e barra transparente](docs/variacoes.png)

Para usar o mesmo visual em outro computador, copie o `settings.json` junto com o `.exe`.

## Limitações

- Aparece só no monitor principal, sempre na parte de baixo, e não se oculta automaticamente.
- O menu Iniciar, a pesquisa e as notificações que se abrem são os do Windows 11.
- O botão direito nos aplicativos não mostra a lista de itens recentes. Para fixar ou desafixar, use o menu Iniciar.
- Programas que já estavam abertos antes da barra podem ficar sem o ícone na bandeja. Aconteceu com o da NVIDIA.
- Em uma barra clara, os ícones brancos da bandeja quase não aparecem.
- A interface está só em português.

## Compilar

Você precisa do Windows e do [SDK do .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/db3n3r/taskbar.git
cd taskbar
dotnet build
```

O programa sai em `bin\Debug\net8.0-windows`. Para gerar o `.exe` único da página de versões, em `publish\`:

```powershell
dotnet publish -p:PublishProfile=SingleExe
```

## Como funciona

O programa não altera arquivos do Windows nem injeta código no Explorer. Ele esconde a barra original e desenha outra no mesmo lugar, em C# e WPF, sem bibliotecas de terceiros. Um segundo processo acompanha o primeiro e devolve a barra original se ele for encerrado à força.

Enquanto está aberto, ele muda duas opções da barra do Windows: ocultar automaticamente e o alinhamento à esquerda. Os valores que você usava são guardados antes, em `taskbar-original.json`, e devolvidos na saída.

| Pasta | Conteúdo |
| --- | --- |
| [`Explorer`](Explorer) | Esconde e devolve a barra original, e reserva o espaço da nova |
| [`TaskButtons`](TaskButtons) | Botões dos aplicativos e das janelas |
| [`Tray`](Tray) | Ícones da bandeja, rede e volume |
| [`Flyouts`](Flyouts) | Calendário, miniaturas, controle de volume e ícones ocultos |
| [`Interop`](Interop) | Chamadas às funções do Windows |

---

Projeto independente, sem vínculo com a Microsoft.
