import { notFound, route } from "@/lib/api";

/** Anything that isn't a resource yet: a JSON 404, for every method. */
const handler = route(notFound);

export { handler as GET, handler as POST, handler as PUT, handler as PATCH, handler as DELETE, handler as OPTIONS };
