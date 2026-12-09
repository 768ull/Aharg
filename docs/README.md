# Documentos PDF do Algorithomus

O workflow \`.github/workflows/documentation-pdfs.yml\` gera dois PDFs independentes após uma compilação Android/Googlebook concluída com sucesso. Também pode ser executado manualmente em GitHub Actions.

1. **Algorithomus-Midias-e-Imagens-APK** - catálogo dos arquivos de imagem, áudio e vídeo encontrados nos APKs Android e Googlebook. Cada item recebe uma página com edição de origem, caminho dentro do APK, tipo MIME, tamanho e SHA-256. O binário original é incorporado como anexo do PDF. Os arquivos são inventariados separadamente por edição; nenhum duplicado entre os dois APKs é eliminado.
2. **Algorithomus-Historia-e-Desenvolvimento** - visão geral da experiência web original, preparação do conteúdo offline e desenvolvimento das aplicações Windows, Android e Googlebook OS.

Os PDFs são publicados numa release separada com o padrão \`Documentacao-Algorithomus-<versão>\` e também ficam como artefatos do GitHub Actions.

Em **Actions > Generate Algorithomus PDF documents > Run workflow**, deixe a tag vazia para usar a release Android-Googlebook mais recente ou informe uma tag específica, como \`Android-Googlebook-1.0.9\`.

O gerador calcula SHA-256, compara a quantidade de anexos do PDF com a quantidade de arquivos detectados e verifica se existe uma página de catálogo para cada item. A geração falha se faltar um anexo ou uma página.
