// The API writes strongly typed IDs either as a plain GUID or as { value }, depending on the endpoint.
export type ApiId = string | { value: string };

export function idOf(id: ApiId): string {
  return typeof id === "string" ? id : id.value;
}
