const progress = document.querySelector("#check-progress");
const progressTitle = document.querySelector("#check-progress-title");
let submittedButton;

for (const form of document.querySelectorAll("[data-check-form]")) {
  form.addEventListener("submit", (event) => {
    if (submittedButton) {
      event.preventDefault();
      return;
    }

    submittedButton = event.submitter || form.querySelector("button");
    progressTitle.textContent = form.dataset.checkForm;
    progress.showModal();
    submittedButton.disabled = true;
  });
}

progress.addEventListener("cancel", (event) => event.preventDefault());

const resultFocus = document.querySelector("#evidence [role=alert]")
  ? document.querySelector("#evidence")
  : document.querySelector(".exhibit-entry .outcome-pill, #evidence .outcome-pill");
resultFocus?.focus();

window.addEventListener("pageshow", ({ persisted }) => {
  if (!persisted || !submittedButton) return;
  submittedButton.disabled = false;
  progress.close();
  submittedButton.focus();
  submittedButton = undefined;
});
