import { http } from "@/utils/http";

export interface Rule {
  word: string;
  replacement?: string;
  category?: string;
  languageType?: number | null;
  stop?: boolean;
}
export interface Filters {
  chinese: number;
  english: number;
  japanese: number;
  dropNumbers: boolean;
  japanesePos: boolean;
  baseForms: boolean;
}
export interface Quality {
  rows: number;
  unique: number;
  singles: number;
  languages: number[];
  empty: number;
  tags: number;
  top: string[];
}
export interface Comparison {
  titles: number;
  before: Quality;
  after: Quality;
  stopped: number;
  lost: number;
}
export interface Dictionary {
  filters: Filters;
  revision: number;
  rules: Rule[];
}
export interface Rebuild {
  status: "idle" | "running" | "paused" | "failed" | "completed";
  done: number;
  total: number;
  version: number;
  revision: number;
  range?: { sourceId?: number; from?: string; to?: string };
}
export interface Token {
  word: string;
  languageType: number;
  category: string;
  count: number;
}
export interface Rank {
  word: string;
  current: number;
  previous: number;
}
const url = "/api/app/rss-word-tools";
export const wordTools = {
  dictionary: () => http.get<Dictionary>(url + "/dictionary"),
  quality: () => http.get<Pick<Quality, "unique" | "rows" | "singles" | "languages"> & { titles: number }>(
    url + "/quality", { timeout: 45000 }),
  compare: (data: Dictionary) => http.post<Comparison>(url + "/compare", { data, timeout: 45000 }),
  save: (data: Dictionary) => http.put<Dictionary>(url + "/dictionary", { data }),
  preview: (title: string) => http.post<Token[]>(url + "/preview", { data: { title } }),
  ranking: (days: number, mode: string, tagsOnly: boolean, sourceId?: number) =>
    http.get<Rank[]>(url + "/ranking", { params: { days, mode, tagsOnly, sourceId }, timeout: 30000 }),
  history: (word: string, sourceId?: number) =>
    http.get<{ day: string; count: number }[]>(url + "/history", { params: { word, sourceId } }),
  status: () => http.get<Rebuild>(url + "/rebuild"),
  start: (data: Rebuild["range"]) => http.post<Rebuild>(url + "/rebuild", { data }),
  control: (action: "pause" | "resume") => http.post<Rebuild>(url + "/rebuild/" + action)
};
