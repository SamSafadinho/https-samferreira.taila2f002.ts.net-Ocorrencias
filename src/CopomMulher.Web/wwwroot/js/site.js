document.addEventListener("DOMContentLoaded", () => {
  const toggle = document.querySelector("[data-menu-toggle]");
  const sidebar = document.getElementById("sidebar");
  toggle?.addEventListener("click", () => sidebar?.classList.toggle("open"));

  document.querySelectorAll(".intervention-picker").forEach(select => {
    select.addEventListener("change", event => {
      const target = event.currentTarget;
      if (!target.value) return;
      target.closest("form")?.requestSubmit();
    });
  });

  const protectedForm = document.querySelector("[data-unsaved-form]");
  if (protectedForm) {
    let dirty = false;
    protectedForm.addEventListener("input", () => dirty = true);
    protectedForm.addEventListener("change", () => dirty = true);
    protectedForm.addEventListener("submit", () => dirty = false);
    window.addEventListener("beforeunload", event => {
      if (!dirty) return;
      event.preventDefault();
      event.returnValue = "";
    });
  }

  document.querySelectorAll("[data-mask='cpf']").forEach(input => {
    input.addEventListener("input", () => {
      const digits = input.value.replace(/\D/g, "").slice(0, 11);
      input.value = digits.replace(/(\d{3})(\d)/, "$1.$2").replace(/(\d{3})(\d)/, "$1.$2").replace(/(\d{3})(\d{1,2})$/, "$1-$2");
    });
  });

  const copyReportButton = document.querySelector("[data-copy-report]");
  copyReportButton?.addEventListener("click", async () => {
    const text = document.getElementById("reportText")?.value ?? "";
    const feedback = document.querySelector("[data-copy-feedback]");
    try {
      await navigator.clipboard.writeText(text);
      if (feedback) feedback.textContent = "✓ Relatório copiado. Agora é só colar no WhatsApp.";
    } catch {
      const field = document.getElementById("reportText");
      field?.select();
      document.execCommand("copy");
      if (feedback) feedback.textContent = "✓ Relatório copiado.";
    }
  });
});
