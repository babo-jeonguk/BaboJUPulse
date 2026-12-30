import { denialReason } from "../../scripts/protect-documents.mjs";

export default {
  id: "protect-documents",
  async setup(ctx) {
    await ctx.permission.hook("evaluate", (event) => {
      if (event.action !== "edit") return;
      const reason = denialReason(event.resources);
      if (reason) {
        event.effect = "deny";
        event.message = reason;
      }
    });
  },
};
