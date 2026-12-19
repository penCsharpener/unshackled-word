/** Route of the paradigm page of a lemma group (`/grammar/:lemmaKey`, the key URL-encoded). */
export const grammarPath = (lemmaKey: string) => `/grammar/${encodeURIComponent(lemmaKey)}`;
