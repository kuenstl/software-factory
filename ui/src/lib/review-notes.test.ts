import { describe, expect, it } from "vitest";
import { noteLabel, noteParts, notesFor } from "./review-notes.ts";
import type { BoardEntry, ChangeNote } from "./types.ts";

const note = (path: string, runId: number, fixRun = false): ChangeNote => ({
  path,
  why: `why ${path}`,
  runId,
  fixRun,
});

const entry = (changeNotes: ChangeNote[] | null | undefined): BoardEntry => ({
  pullRequestId: 1,
  title: "t",
  fromBranch: "factory/ACME-101-1",
  toBranch: "main",
  review: null,
  findings: [],
  ticketKey: "ACME-101",
  promptVersion: "v1",
  night: null,
  changeNotes,
});

describe("notesFor", () => {
  it("notesFor_WhenTheRunAndAFixRunNamedTheFile_ShouldGiveBothInOrder", () => {
    const notes = notesFor(
      entry([note("a.cs", 1), note("b.cs", 1), note("a.cs", 2, true)]),
      "a.cs",
    );

    expect(notes.map((n) => n.runId)).toEqual([1, 2]);
  });

  it("notesFor_WhenTheEntryHasNoNotes_ShouldGiveNone", () => {
    expect(notesFor(entry(undefined), "a.cs")).toEqual([]);
    expect(notesFor(entry(null), "a.cs")).toEqual([]);
  });
});

describe("noteLabel", () => {
  it("noteLabel_WhenARunWroteIt_ShouldNameTheRun", () => {
    expect(noteLabel(note("a.cs", 7))).toBe("Agent's note, run 7");
  });

  it("noteLabel_WhenAReviewFixRunWroteIt_ShouldSayFixRun", () => {
    expect(noteLabel(note("a.cs", 9, true))).toBe("Agent's note, fix run 9");
  });
});

describe("noteParts", () => {
  it("noteParts_WhenTheNoteNamesCodeInBackticks_ShouldGiveCodeSpansHighlightedInTheFilesLanguage", () => {
    const parts = noteParts(
      "added `BoostOffset` and `return 1;` here",
      "src/Thermostat.cs",
    );

    expect(parts.map((p) => p.kind)).toEqual([
      "text",
      "code",
      "text",
      "code",
      "text",
    ]);
    expect(parts[0]).toEqual({ kind: "text", text: "added " });
    const returnCode = parts[3];
    expect(
      returnCode.kind === "code" &&
        returnCode.tokens.find((t) => t.text === "return")?.kind,
    ).toBe("keyword");
    expect(
      returnCode.kind === "code" &&
        returnCode.tokens.map((t) => t.text).join(""),
    ).toBe("return 1;");
  });

  it("noteParts_WhenABacktickIsNotClosed_ShouldKeepItAsText", () => {
    expect(noteParts("a `b c", "x.cs")).toEqual([
      { kind: "text", text: "a `b c" },
    ]);
  });
});
