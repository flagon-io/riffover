/**
 * The shop: guitars first (getting a guitar in players' hands matters most), then drum kits and mics,
 * accessories and merch.
 *
 * Gear links are Amazon Associates links (tag syntaqx-20): built as amazon.com/dp/<ASIN>?tag=…, or the
 * short links SiteStripe made. The rules that keep them allowed and honest:
 * - Every shop page carries the Associates disclosure, and links are rel="sponsored".
 * - No prices (they go stale; Associates only allows live prices from its API) and no Amazon product
 *   images (only through Amazon's product API; SiteStripe no longer offers image links). Cards show
 *   our own low-poly illustration of the product instead (components/shop/ProductArt.tsx: hand-drawn
 *   shapes, never traced from or copied out of a store listing, no maker logos), with the text over it.
 *   A `photo` is only ever one we took ourselves. A new product needs a drawing there too.
 * - Compatibility says only what's known. Riffover's default guitar layout is built for controllers that
 *   show up in Windows as an Xbox controller (XInput); anything else is mapped once in the binding wizard.
 *   A card says "Tested with Riffover" only for an edition we've played on (`tested`); the rest say they
 *   haven't been tested yet. Drum kits follow the same rule (`instrument: "drums"`): untested until we've
 *   played on one. Mics are described plainly, with no claim about what Riffover does with them.
 */

export type Category = "guitars" | "drums" | "mics" | "accessories" | "merch";

/** How a guitar gets going in Riffover. */
export type Setup = "default" | "bind";

/** A color or edition. `setup` overrides the product's when editions differ (Xbox vs PlayStation). */
export type Variant = { label: string; href: string; body: string; setup?: Setup; /** We've played Riffover on this edition. */ tested?: boolean };

export type Product = {
  id: string;
  category: Category;
  name: string;
  edition: string;
  blurb: string;
  /** Who makes it, shown above the model name. */
  maker?: string;
  /** Guitars only. */
  setup?: Setup;
  /** Gear you play Riffover on that isn't a guitar, so the card says whether we've tested it. */
  instrument?: "drums";
  /** Color/edition options; the first is the card's main link. */
  variants: Variant[];
  badge?: string;
  /** Merch that isn't for sale yet. */
  soon?: boolean;
  /** The shop's lead product, shown big above the grid. */
  featured?: boolean;
  /** A photo we own (public/…), never one copied from a store listing. */
  photo?: string;
};

const amazon = (asin: string) => `https://www.amazon.com/dp/${asin}?tag=syntaqx-20`;

export const products: Product[] = [
  // Guitars. The Riffmaster leads: it's the guitar on our desk.
  {
    id: "riffmaster",
    category: "guitars",
    maker: "PDP",
    name: "PDP Riffmaster",
    edition: "Xbox & PC or PlayStation",
    blurb:
      "The guitar on our desk, and the one Riffover is tested on. Full-size and wireless, with a rechargeable battery and a headphone jack. The Xbox & PC edition works with no setup, tilt and whammy included.",
    setup: "default",
    featured: true,
    badge: "Our pick",
    variants: [
      { label: "Xbox & PC", href: amazon("B0CWN15TRF"), body: "#141418", setup: "default", tested: true },
      { label: "PlayStation", href: "https://link.amazon/B02ClFCZC", body: "#141418", setup: "bind" },
    ],
  },
  {
    id: "crkd-les-paul-xbox",
    category: "guitars",
    maker: "CRKD",
    name: "CRKD Gibson Les Paul",
    edition: "Xbox & PC edition",
    blurb: "An Xbox-licensed guitar. Riffover reads Xbox One and Series guitars through their dongle with no setup; we've played on the Riffmaster's, not this one yet.",
    setup: "default",
    badge: "Easiest setup",
    variants: [{ label: "Black Tribal", href: amazon("B0DZ73PJNF"), body: "#18181d" }],
  },

  {
    id: "crkd-sg",
    category: "guitars",
    maker: "CRKD",
    name: "CRKD Gibson SG",
    edition: "PS5, PS4 & PC edition",
    blurb: "The SG body in its 20th Anniversary finishes. On PC, map its frets once in the binding wizard.",
    setup: "bind",
    variants: [
      { label: "Cherry", href: amazon("B0GYFCLQPJ"), body: "#8e1b22" },
      { label: "Black", href: amazon("B0FZTG1QK6"), body: "#151518" },
    ],
  },
  {
    id: "crkd-les-paul-multi",
    category: "guitars",
    maker: "CRKD",
    name: "CRKD Gibson Les Paul",
    edition: "Multi-platform edition",
    blurb: "The multi-platform Les Paul. It isn't the Xbox edition, so map its frets once in the binding wizard.",
    setup: "bind",
    variants: [{ label: "Ebony", href: amazon("B0GT2MZ97R"), body: "#101013" }],
  },

  {
    id: "wireless-pc-guitar",
    category: "guitars",
    name: "Wireless guitar for PC",
    edition: "USB dongle",
    blurb: "A wireless guitar controller sold for desktop play, with a USB dongle. Map it once in the binding wizard.",
    setup: "bind",
    variants: [{ label: "See colors", href: "https://link.amazon/B07yl5BGM", body: "#2a2a33" }],
  },
  {
    id: "doyo-pc",
    category: "guitars",
    maker: "DOYO",
    name: "DOYO PC guitar",
    edition: "PS3 & PC, USB dongle",
    blurb: "A budget wireless guitar with a USB dongle for PC. Map it once in the binding wizard.",
    setup: "bind",
    badge: "Budget pick",
    variants: [{ label: "See colors", href: amazon("B09PXYSB5B"), body: "#1d1d24" }],
  },

  // Drum kits: electronic kits with USB-MIDI, the way a kit talks to a computer.
  {
    id: "alesis-nitro-max",
    category: "drums",
    maker: "Alesis",
    name: "Alesis Nitro Max",
    edition: "8-piece mesh kit, USB-MIDI",
    blurb:
      "A popular first full kit: quiet mesh pads with a 10\" dual-zone snare and three 8\" toms, 440+ sounds, Bluetooth for playing along, and USB-MIDI to a computer.",
    instrument: "drums",
    badge: "Our pick",
    variants: [{ label: "Kit", href: amazon("B0C43R8SRB"), body: "#1b1b21" }],
  },
  {
    id: "alesis-turbo-mesh",
    category: "drums",
    maker: "Alesis",
    name: "Alesis Turbo Mesh Kit",
    edition: "7-piece mesh kit, USB-MIDI",
    blurb: "A long-running budget kit: seven mesh pieces, 100+ sounds and 30 play-along tracks, with a USB port that sends MIDI to a computer.",
    instrument: "drums",
    badge: "Budget pick",
    variants: [{ label: "Kit", href: amazon("B07HYTRL7D"), body: "#202027" }],
  },
  {
    id: "alesis-debut",
    category: "drums",
    maker: "Alesis",
    name: "Alesis Debut Kit",
    edition: "Kids' mesh kit",
    blurb: "A kit sized for kids, with four mesh pads, three cymbal pads, 120 sounds, and a stool, sticks and headphones in the box. Its module has a USB port for MIDI.",
    instrument: "drums",
    badge: "For kids",
    variants: [{ label: "Kit", href: amazon("B08MFQKTB8"), body: "#26262e" }],
  },
  {
    id: "roland-td-02kv",
    category: "drums",
    maker: "Roland",
    name: "Roland TD-02KV",
    edition: "V-Drums kit, USB-MIDI",
    blurb: "Roland's entry V-Drums kit: a mesh snare on a compact rack, the TD-02 module with its built-in coaching exercises, and USB-MIDI to a computer.",
    instrument: "drums",
    variants: [{ label: "Kit", href: amazon("B0BQFK6ZFB"), body: "#17171c" }],
  },

  // Microphones: USB, so no audio interface needed.
  {
    id: "hyperx-solocast",
    category: "mics",
    maker: "HyperX",
    name: "HyperX SoloCast",
    edition: "USB-C desk mic",
    blurb: "A small plug-and-play USB condenser mic with tap-to-mute and a light that shows when it's live. Its stand swivels, and it fits a boom arm too.",
    variants: [{ label: "Black", href: amazon("B08KFL3SFV"), body: "#16161b" }],
  },
  {
    id: "fifine-k669b",
    category: "mics",
    maker: "FIFINE",
    name: "FIFINE K669B",
    edition: "USB desk mic",
    blurb: "A metal USB condenser mic on a tripod, with a volume knob on the front. A cheap, well-liked way to get a mic on your desk.",
    badge: "Budget pick",
    variants: [{ label: "Black", href: amazon("B06XCKGLTP"), body: "#1d1d23" }],
  },
  {
    id: "blue-yeti",
    category: "mics",
    maker: "Logitech for Creators",
    name: "Blue Yeti",
    edition: "USB desk mic",
    blurb: "A big, well-known USB mic: three capsules, four pickup patterns, gain, mute and a headphone jack on the mic, on a heavy desktop stand.",
    variants: [{ label: "Blackout", href: amazon("B00N1YPXW2"), body: "#141418" }],
  },

  // Accessories
  {
    id: "xbox-360-receiver",
    category: "accessories",
    maker: "Mcbazel",
    name: "Wireless receiver for Xbox 360",
    edition: "USB, for Windows",
    blurb: "Already own a wireless Xbox 360 guitar? This lets it connect to a PC, where it uses Riffover's default layout.",
    variants: [{ label: "Mcbazel", href: amazon("B076GZFLR3"), body: "#1a1a1f" }],
  },
  {
    id: "wall-hanger",
    category: "accessories",
    maker: "String Swing",
    name: "String Swing wall hanger",
    edition: "Black walnut",
    blurb: "A classic guitar hanger to keep your guitar on the wall between sets. Check the fit for your controller's neck.",
    variants: [{ label: "Black walnut", href: amazon("B00A2WZJDE"), body: "#3b2a1e" }],
  },
  {
    id: "crkd-neck",
    category: "accessories",
    maker: "CRKD",
    name: "CRKD Les Paul neck",
    edition: "Pro mechanical frets",
    blurb: "A swap-in neck with mechanical frets for CRKD Les Paul controllers.",
    variants: [{ label: "Neck", href: amazon("B0FMFYG247"), body: "#18181d" }],
  },

  // Merch: nothing for sale yet.
  {
    id: "logo-tee",
    category: "merch",
    name: "Riffover logo tee",
    edition: "Coming soon",
    blurb: "The chrome-and-gold logo on a black tee.",
    soon: true,
    variants: [],
  },
  {
    id: "sticker-pack",
    category: "merch",
    name: "Sticker pack",
    edition: "Coming soon",
    blurb: "The logo and the five fret gems, for laptops, cases and guitars.",
    soon: true,
    variants: [],
  },
];

export const categories: { id: Category; label: string; href: string; title: string; lede: string }[] = [
  {
    id: "guitars",
    label: "Guitars",
    href: "/shop/guitars",
    title: "Guitars",
    lede: "Riffover is better with a guitar in your hands. These are the controllers we'd look at first, and what it takes to set each one up.",
  },
  {
    id: "drums",
    label: "Drums",
    href: "/shop/drums",
    title: "Drums",
    lede: "Electronic drum kits we'd look at, all of them kits that connect to a computer over USB-MIDI.",
  },
  {
    id: "mics",
    label: "Mics",
    href: "/shop/mics",
    title: "Mics",
    lede: "USB microphones we'd look at, all of them plugging straight into your computer with no audio interface.",
  },
  {
    id: "accessories",
    label: "Accessories",
    href: "/shop/accessories",
    title: "Accessories",
    lede: "Receivers, hangers and upgrades for the guitar you have.",
  },
  {
    id: "merch",
    label: "Merch",
    href: "/shop/merch",
    title: "Merch",
    lede: "Riffover shirts and stickers are in the works. Nothing's for sale yet.",
  },
];

export const disclosure = "As an Amazon Associate, Riffover earns from qualifying purchases.";
