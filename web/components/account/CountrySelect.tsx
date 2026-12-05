"use client";

import { Check, ChevronsUpDown } from "lucide-react";
import { useState } from "react";
import { Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/shadcn/command";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/shadcn/popover";
import { cn } from "@/lib/utils";
import { inputClass } from "../forms";

type Country = { code: string; name: string };

/** Word starts rank first ("can" finds Canada), then anywhere in the name; nothing fuzzy. */
function matchCountry(value: string, search: string) {
  const v = value.toLowerCase();
  const q = search.trim().toLowerCase();
  if (!q) return 1;
  if (v.startsWith(q)) return 1;
  if (v.split(/[\s(),.-]+/).some((w) => w.startsWith(q))) return 0.8;
  return v.includes(q) ? 0.4 : 0;
}

/**
 * Country or region, as a searchable list: type a few letters instead of scrolling ~250 names. The choice
 * goes into the form as a hidden `name` field, so the server action reads it like the old <select>.
 */
export function CountrySelect({
  id,
  name,
  countries,
  defaultValue,
  invalid,
}: {
  id: string;
  name: string;
  countries: Country[];
  defaultValue: string | null;
  invalid?: boolean;
}) {
  const [open, setOpen] = useState(false);
  const [value, setValue] = useState(defaultValue ?? "");
  const picked = countries.find((c) => c.code === value);

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <input type="hidden" name={name} value={value} />
      <PopoverTrigger asChild>
        <button
          id={id}
          type="button"
          role="combobox"
          aria-expanded={open}
          aria-controls={`${id}-list`}
          aria-invalid={invalid}
          className={cn(inputClass, "flex items-center justify-between gap-3 text-left", !picked && "text-white/60")}
        >
          <span className="truncate">{picked ? picked.name : "Select your country or region"}</span>
          <ChevronsUpDown className="size-4 shrink-0 text-white/50" aria-hidden="true" />
        </button>
      </PopoverTrigger>
      <PopoverContent align="start" className="w-(--radix-popover-trigger-width) border-white/15 bg-popover p-0 text-white">
        <Command filter={matchCountry}>
          <CommandInput placeholder="Search countries and regions" className="text-base" />
          <CommandList id={`${id}-list`} className="max-h-72">
            <CommandEmpty>No match. Try another spelling.</CommandEmpty>
            <CommandGroup>
              {countries.map((c) => (
                <CommandItem
                  key={c.code}
                  value={`${c.name} ${c.code}`}
                  onSelect={() => {
                    setValue(c.code);
                    setOpen(false);
                  }}
                  className="data-[selected=true]:bg-amber data-[selected=true]:text-ink data-[selected=true]:[&_svg]:text-ink"
                >
                  <Check className={cn("size-4 text-current", c.code === value ? "opacity-100" : "opacity-0")} aria-hidden="true" />
                  {c.name}
                </CommandItem>
              ))}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
