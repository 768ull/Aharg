# Documentos PDF do Algorithomus

O workflow `.github/workflows/documentation-pdfs.yml` gera dois PDFs independentes após uma compilação Android/Googlebook concluída com sucesso. Também é executado automaticamente quando o gerador ou esta documentação é alterado.

1. **Algorithomus-Imagens-APK** - galeria com todas as imagens encontradas separadamente nos APKs Android e Googlebook. O PDF contém somente imagens: nenhum áudio ou vídeo aparece como página ou anexo. Cada imagem ocupa uma página inteira na sua proporção original, sem cortes, esticamento, legendas ou páginas em branco. Os arquivos originais de imagem ficam anexados ao PDF para preservação integral. Imagens animadas mostram o primeiro quadro na página, mas o original animado permanece anexado.
2. **Algorithomus-Historia-e-Desenvolvimento** - visão geral da experiência web original, preparação do conteúdo offline e desenvolvimento das aplicações Windows, Android e Googlebook OS.

Os PDFs são publicados numa release separada com o padrão `Documentacao-Algorithomus-<versão>-Corrigido` e também ficam como artefatos do GitHub Actions.

Em **Actions > Generate Algorithomus PDF documents > Run workflow**, deixe a tag vazia para usar a release Android-Googlebook mais recente ou informe uma tag específica, como `Android-Googlebook-1.0.9`.

O gerador valida que existe exatamente uma imagem visível por página, que a imagem ocupa a página sem cortes, que o número de páginas corresponde ao número de imagens e que todos os anexos são arquivos de imagem. Se qualquer imagem não puder ser renderizada, a geração falha em vez de publicar uma página branca.
