import { f } from "./a";

export function outer(): void {
  function inner(): void {
    f();
  }
  inner();
}