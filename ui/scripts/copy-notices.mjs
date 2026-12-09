// Copies the project's LICENSE and THIRD-PARTY-NOTICES.md next to the built UI, so the
// notices of the packages compiled into the bundle ship with it (QUAL-012, ADR-0036).
import { copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../../', import.meta.url));
const out = `${root}src/Factory.Web/wwwroot/ui/`;

for (const file of ['LICENSE', 'THIRD-PARTY-NOTICES.md']) {
  copyFileSync(root + file, out + file);
}
