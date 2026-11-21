// LICENSE
//
//   This software is dual-licensed to the public domain and under the following
//   license: you are granted a perpetual, irrevocable license to copy, modify,
//   publish, and distribute this file as you see fit.
//
// VERSION
//   0.2.0  (2017-02-18)  Scored matches perform exhaustive search for best score
//   0.1.0  (2016-03-28)  Initial release
//
// AUTHOR
//   Forrest Smith
//
// CONTRIBUTORS
//   Jørgen Tjernø - async helper
//   Anurag Awasthi - updated to 0.2.0
//
// fts_fuzzy_match from forrestthewoods/lib_fts (https://github.com/forrestthewoods/lib_fts), ported to C# for Repo City
// from code/fts_fuzzy_match.js at commit 350529579db315c3d0c579f70d871ef13400d418. The scoring constants are the
// JavaScript's. Changes in the port:
//   - the matched positions come back to the caller (as in the C++ version), so a result can highlight them;
//   - the recursion limit counts calls across the whole search (as in the C++ version), not per level;
//   - '/', '-' and '.' are separators too, besides '_' and ' ' (repo ids are owner/name; the file says to tune it);
//   - a quick in-order check rejects strings that can't match before the scored search.
// The async helper isn't ported.

using System;

namespace Fts
{
    public static class FuzzyMatch
    {
        const int SequentialBonus = 15;          // bonus for adjacent matches
        const int SeparatorBonus = 30;           // bonus if match occurs after a separator
        const int CamelBonus = 30;               // bonus if match is uppercase and prev is lower
        const int FirstLetterBonus = 15;         // bonus if the first letter is matched
        const int LeadingLetterPenalty = -5;     // penalty applied for every letter in str before the first match
        const int MaxLeadingLetterPenalty = -15; // maximum penalty for leading letters
        const int UnmatchedLetterPenalty = -1;   // penalty for every letter in str that isn't matched
        const int RecursionLimit = 10;

        /// <summary>True if each character in pattern is found in order within str, ignoring case.</summary>
        public static bool Simple(string pattern, string str)
        {
            if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(str)) return false;
            int patternIdx = 0, strIdx = 0;
            while (patternIdx != pattern.Length && strIdx != str.Length)
            {
                if (char.ToLowerInvariant(pattern[patternIdx]) == char.ToLowerInvariant(str[strIdx])) ++patternIdx;
                ++strIdx;
            }
            return patternIdx == pattern.Length;
        }

        /// <summary>
        /// True if pattern is found in str, with a score for the best way it matches (higher is better; the range isn't
        /// fixed and grows with the pattern). If <paramref name="matches"/> is given (at least pattern.Length long), it
        /// gets the positions in str of the matched letters.
        /// </summary>
        public static bool Match(string pattern, string str, out int score, int[] matches = null)
        {
            score = 0;
            if (!Simple(pattern, str) || pattern.Length > 256) return false;
            if (matches == null || matches.Length < pattern.Length) matches = new int[pattern.Length];
            int recursionCount = 0;
            return Recursive(pattern, str, 0, 0, null, matches, 0, ref recursionCount, out score);
        }

        static bool Recursive(string pattern, string str, int patternCurIndex, int strCurrIndex, int[] srcMatches, int[] matches,
                              int nextMatch, ref int recursionCount, out int outScore)
        {
            outScore = 0;

            // Return if recursion limit is reached.
            if (++recursionCount >= RecursionLimit) return false;

            // Return if we reached ends of strings.
            if (patternCurIndex == pattern.Length || strCurrIndex == str.Length) return false;

            // Recursion params
            bool recursiveMatch = false;
            int[] bestRecursiveMatches = null;
            int bestRecursiveScore = 0;

            // Loop through pattern and str looking for a match.
            bool firstMatch = true;
            while (patternCurIndex < pattern.Length && strCurrIndex < str.Length)
            {
                // Match found.
                if (char.ToLowerInvariant(pattern[patternCurIndex]) == char.ToLowerInvariant(str[strCurrIndex]))
                {
                    if (firstMatch && srcMatches != null)
                    {
                        Array.Copy(srcMatches, matches, nextMatch);
                        firstMatch = false;
                    }

                    var recursiveMatches = new int[matches.Length];
                    if (Recursive(pattern, str, patternCurIndex, strCurrIndex + 1, matches, recursiveMatches, nextMatch,
                                  ref recursionCount, out int recursiveScore))
                    {
                        // Pick best recursive score.
                        if (!recursiveMatch || recursiveScore > bestRecursiveScore)
                        {
                            bestRecursiveMatches = recursiveMatches;
                            bestRecursiveScore = recursiveScore;
                        }
                        recursiveMatch = true;
                    }

                    matches[nextMatch++] = strCurrIndex;
                    ++patternCurIndex;
                }
                ++strCurrIndex;
            }

            bool matched = patternCurIndex == pattern.Length;
            if (matched)
            {
                outScore = 100;

                // Apply leading letter penalty
                int penalty = LeadingLetterPenalty * matches[0];
                if (penalty < MaxLeadingLetterPenalty) penalty = MaxLeadingLetterPenalty;
                outScore += penalty;

                // Apply unmatched penalty
                outScore += UnmatchedLetterPenalty * (str.Length - nextMatch);

                // Apply ordering bonuses
                for (int i = 0; i < nextMatch; i++)
                {
                    int currIdx = matches[i];
                    if (i > 0 && currIdx == matches[i - 1] + 1) outScore += SequentialBonus;

                    // Check for bonuses based on neighbor character value.
                    if (currIdx > 0)
                    {
                        char neighbor = str[currIdx - 1], curr = str[currIdx];
                        if (char.IsLower(neighbor) && char.IsUpper(curr)) outScore += CamelBonus; // camel case
                        if (IsSeparator(neighbor)) outScore += SeparatorBonus;
                    }
                    else outScore += FirstLetterBonus; // first letter
                }
            }

            // Return best result
            if (recursiveMatch && (!matched || bestRecursiveScore > outScore))
            {
                // Recursive score is better than "this"
                Array.Copy(bestRecursiveMatches, matches, pattern.Length);
                outScore = bestRecursiveScore;
                return true;
            }
            return matched; // "this" score is better than recursive (or nothing matched)
        }

        static bool IsSeparator(char c) => c == '_' || c == ' ' || c == '/' || c == '-' || c == '.';
    }
}
