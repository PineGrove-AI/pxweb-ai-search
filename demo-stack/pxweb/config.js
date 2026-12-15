// nginx.conf passes /api/ on to PxWebApi, so it has PxWeb's own address.
const apiUrl = `${globalThis.location.origin}/api/v2`;

// PxWebApi's languages, so they are only set there (LANGUAGES). PxWeb needs them before it starts, hence
// the synchronous request; without an answer it is Danish only. PxWeb's own texts are in Danish (this
// deployment's: locales/da and content/da, mounted into the image), English, Norwegian, Swedish and
// Arabic. Any other language shows the English ones (nginx.conf).
const language = (() => {
  try {
    const request = new XMLHttpRequest();
    request.open("GET", `${apiUrl}/config`, false);
    request.send();
    const { languages, defaultLanguage } = JSON.parse(request.responseText);
    if (languages.length > 0) {
      return {
        supported: languages.map(({ id, label }) => ({ shorthand: id, languageName: label })),
        default: defaultLanguage,
      };
    }
  } catch (error) {
    console.error("PxWebApi's languages could not be read", error);
  }
  return { supported: [{ shorthand: "da", languageName: "Dansk" }], default: "da" };
})();

globalThis.PxWeb2Config = {
  language: {
    supportedLanguages: language.supported,
    defaultLanguage: language.default,
    fallbackLanguage: language.default,
    showDefaultLanguageInPath: true,
    positionInPath: "after",
  },
  baseApplicationPath: "/",
  apiUrl,
  maxDataCells: 150000,
  useDynamicContentInTitle: false,
  showBreadCrumbOnStartPage: false,
  specialCharacters: [".", "..", ":", "-", "...", "*"],
  // Variables left out of the start page's variable filter: the contents and time variables, which
  // nearly every table has.
  variableFilterExclusionList: {
    da: ["indhold", "tid", "år", "kvartal", "måned"],
  },
  homePage: {
    da: "", // Set to the Danish homepage URL
  },
};
