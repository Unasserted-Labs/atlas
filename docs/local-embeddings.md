# Local embeddings

The standalone publish scripts run `node scripts/prepare-embeddings.mjs` before compilation. A clean build downloads about 30 MB from Hugging Face. The script verifies file sizes and SHA-256 hashes before replacing any file. The model, vocabulary and this notice are embedded in the backend executable. There is no model download or external embedding service at runtime.

For a development build with semantic matching, run the same command from the repository root before `dotnet build`. A normal source build without those assets remains available. To prepare the model offline, copy the two files listed below into the ignored `artifacts/potion-base-8M/` directory on the build machine. The script reuses a verified cache without making network requests. A publish fails if the model cannot be verified or retrieved.

## Provenance

[Minish Lab, potion-base-8M](https://huggingface.co/minishlab/potion-base-8M/tree/bf8b056651a2c21b8d2565580b8569da283cab23) is a static embedding model with 29,528 vocabulary entries and 256 dimensions. The [pinned model card](https://huggingface.co/minishlab/potion-base-8M/blob/bf8b056651a2c21b8d2565580b8569da283cab23/README.md) identifies its license as MIT and credits [Model2Vec](https://github.com/MinishLab/model2vec) and [Tokenlearn](https://github.com/MinishLab/tokenlearn). The build uses the original files without conversion.

| File | SHA-256 |
| --- | --- |
| model.safetensors | f65d0f325faadc1e121c319e2faa41170d3fa07d8c89abd48ca5358d9a223de2 |
| vocab.txt | 1394523a67ddd404a825428018c0582a6998bcfa044ecbcbf1f4d71adb94c61c |

## MIT License

[Tokenlearn](https://github.com/MinishLab/tokenlearn/blob/main/LICENSE) — Copyright (c) 2024 The Minish Lab

[Model2Vec](https://github.com/MinishLab/model2vec/blob/main/LICENSE) — Copyright (c) 2024 Thomas van Dongen

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
