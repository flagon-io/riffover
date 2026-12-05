/** Part names for people, from open-ended ids: "expert_plus" → "Expert+", "guitar" → "Guitar". */
export const difficultyLabel = (d: string) => (d === "expert_plus" ? "Expert+" : d.replace(/_/g, " ").replace(/^\w/, (c) => c.toUpperCase()));
export const instrumentLabel = (i: string) => i.replace(/_/g, " ").replace(/^\w/, (c) => c.toUpperCase());
