// SPDX-License-Identifier: AGPL-3.0-only
// Test-only functions that deliberately exceed the engine limits.
"use strict";
function spinForever() { while (true) { /* busy loop */ } }
function manyStatements() { let i = 0; while (i < 1e9) { i++; } return i; }
function recurse(n) { return n <= 0 ? 0 : 1 + recurse(n - 1); }
function allocate() { const chunks = []; for (let i = 0; i < 1e6; i++) { chunks.push(new Array(1000).fill(i)); } return chunks.length; }
function regexBomb() { return /^(a+)+$/.test("a".repeat(40) + "b"); }
function __invoke(functionName) { return JSON.stringify(globalThis[functionName](100000)); }
