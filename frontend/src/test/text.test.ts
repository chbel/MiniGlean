import { citedSources, linkCitations, markWords, trimOverlap } from "../lib/text";
import type { Source } from "../lib/types";

const source = (number: number): Source => ({ number, documentId: "d", title: "Doc", page: 1, passageId: number, text: "" });

test("only known source numbers become citations", () => {
  expect(linkCitations("Yes [1], maybe [7], link [1](http://x)", [source(1)])).toBe("Yes [1](#source-1), maybe [7], link [1](http://x)");
  expect(citedSources("a [2] b [2]", [source(1), source(2)]).map((s) => s.number)).toEqual([2]);
});

test("a full stop is placed before the citations it follows", () => {
  expect(linkCitations("Safe [1][2].\nNext", [source(1), source(2)])).toBe("Safe. [1](#source-1)[2](#source-2)\nNext");
});

test("text shared by neighbouring passages is shown once", () => {
  const passages = [{ id: 1, page: 1, text: "Leave must be approved by a manager." }, { id: 2, page: 1, text: "approved by a manager. Send the form early." }, { id: 3, page: 2, text: "Send the form early." }];
  expect(trimOverlap(passages).map((p) => p.text)).toEqual(["Leave must be approved by a manager.", "Send the form early.", "Send the form early."]);
});

test("query words are marked as whole words in any script", () => {
  expect(markWords("Congé payé, congés", "congé").filter((p) => p.hit).map((p) => p.text)).toEqual(["Congé"]);
  expect(markWords("عدد الإجازات", "الإجازات").some((p) => p.hit)).toBe(true);
  expect(markWords("a+b", "+(")).toEqual([{ text: "a+b", hit: false }]);
});
