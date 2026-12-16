// Build-time only. No project data, credentials, or runtime model downloads.
import { createHash, randomUUID } from 'node:crypto';
import { mkdir, readFile, rename, rm, stat, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const cache = fileURLToPath(new URL('../artifacts/potion-base-8M/', import.meta.url));
const revision = 'bf8b056651a2c21b8d2565580b8569da283cab23';
const source = 'https://huggingface.co/minishlab/potion-base-8M/resolve/' + revision + '/';
const digest = bytes => createHash('sha256').update(bytes).digest('hex');

async function download(name, size, sha256) {
  const response = await fetch(source + name, { signal: AbortSignal.timeout(90000) });
  if (!response.ok || !response.body) throw new Error('Download failed with HTTP ' + response.status);
  const bytes = Buffer.alloc(size);
  let offset = 0;
  for await (const chunk of response.body) {
    if (offset + chunk.length > size) throw new Error('Unexpected download size');
    bytes.set(chunk, offset);
    offset += chunk.length;
  }
  if (offset !== size || digest(bytes) !== sha256) throw new Error('Size or SHA-256 mismatch');
  return bytes;
}

async function prepare(name, size, sha256) {
  const path = join(cache, name);
  const existing = await stat(path).catch(error => {
    if (error.code !== 'ENOENT') throw error;
  });
  if (existing?.size === size && digest(await readFile(path)) === sha256) {
    console.log('Verified cached ' + name);
    return;
  }

  console.log('Fetching pinned potion-base-8M ' + name);
  let bytes;
  for (let attempt = 1; attempt <= 3; attempt++) {
    try {
      bytes = await download(name, size, sha256);
      break;
    } catch (error) {
      if (attempt === 3) throw new Error('Cannot prepare ' + name + '. See docs/local-embeddings.md.', { cause: error });
      await new Promise(resolve => setTimeout(resolve, attempt * 1500));
    }
  }
  const temporary = path + '.' + randomUUID() + '.tmp';
  try {
    await writeFile(temporary, bytes, { flag: 'wx' });
    await rename(temporary, path);
  } finally {
    await rm(temporary, { force: true });
  }
}

await mkdir(cache, { recursive: true });
await prepare('vocab.txt', 219690, '1394523a67ddd404a825428018c0582a6998bcfa044ecbcbf1f4d71adb94c61c');
await prepare('model.safetensors', 30236760, 'f65d0f325faadc1e121c319e2faa41170d3fa07d8c89abd48ca5358d9a223de2');
