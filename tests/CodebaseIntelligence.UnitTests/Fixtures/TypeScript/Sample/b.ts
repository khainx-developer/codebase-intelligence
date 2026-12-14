import { f } from "./a";
import lodash from "lodash";
import { missing } from "./nope";

export function g(): void {
  f();
}

const anyVal: any = null;

export function unresolvedCall(): void {
  anyVal();
}

export function viaUnresolvedImport(): void {
  missing();
}